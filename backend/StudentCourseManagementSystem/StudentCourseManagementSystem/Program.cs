using Dapper;
using StudentCourseManagementSystem.Data;
using StudentCourseManagementSystem.Helpers;

var builder = WebApplication.CreateBuilder(args);

// default url http://localhost:8080.
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls("http://localhost:8080");
}

// mapping postgres snake_case automatically.
DefaultTypeMap.MatchNamesWithUnderscores = true;

//configuring connection string
var pgConnectionString = DbConnectionHelper.GetPostgresConnectionString(builder.Configuration);

// services
builder.Services.AddSingleton(new DbConnectionFactory(pgConnectionString));

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();
