using Dapper;
using Microsoft.AspNetCore.Mvc;
using StudentCourseManagementSystem.Data;
using StudentCourseManagementSystem.Helpers;
using StudentCourseManagementSystem.Services;

var builder = WebApplication.CreateBuilder(args);

// default url http://localhost:8080.
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls("http://localhost:8080");
}

// mapping postgres snake_case automatically.
DefaultTypeMap.MatchNamesWithUnderscores = true;

// configuring connection string (remember to set DATABASE_URL environment variable)
var pgConnectionString = DbConnectionHelper.GetPostgresConnectionString(builder.Configuration);

// services
builder.Services.AddSingleton(new DbConnectionFactory(pgConnectionString));
builder.Services.AddSingleton<RedisCacheHelper>();
builder.Services.AddScoped<BranchService>();
builder.Services.AddScoped<BranchService>();
builder.Services.AddScoped<ProgramService>();
builder.Services.AddScoped<StudentService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<ReportService>();

//changing the default model validation error response to a custom one
builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var firstError = context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) 
                ? "Invalid input value." 
                : e.ErrorMessage)
                .FirstOrDefault() ?? "Invalid request body.";

            return new BadRequestObjectResult(new { error = firstError });
        };
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// allowing cors requests from any origin, header, and method
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var app = builder.Build();

// zero-setup on any machine with postgres (db and tables auto created).
await SchemaInitializer.EnsureSchemaAsync(pgConnectionString, app.Logger);

// global exception handler middleware
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        context.Response.StatusCode = 500;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            error = "An unexpected server error occurred. Please try again."
        });
    });
});

// using swagger dev and prod environments
app.UseSwagger();
app.UseSwaggerUI();

app.UseCors();
app.MapControllers();

app.Run();
