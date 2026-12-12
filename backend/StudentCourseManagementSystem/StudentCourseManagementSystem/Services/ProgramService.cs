using Dapper;
using Npgsql;
using StudentCourseManagementSystem.Data;
using StudentCourseManagementSystem.DTOs.Course;
using StudentCourseManagementSystem.DTOs.ProgramForStudents;
using StudentCourseManagementSystem.Helpers;

namespace StudentCourseManagementSystem.Services;

public class ProgramService
{
    private const string ProgramsCacheKey = "programs:all";
    private readonly DbConnectionFactory _db;
    private readonly RedisCacheHelper _cache;

    public ProgramService(DbConnectionFactory db, RedisCacheHelper cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<ServiceResult<ProgramDetails>> CreateProgramAsync(ProgramCreate request)
    {
        var programName = request.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(programName))
        {
            return ServiceResult<ProgramDetails>.Fail(400, "Program name is required.");
        }

        if (programName.Length > 200)
        {
            return ServiceResult<ProgramDetails>.Fail(400, "Program name must be at most 200 characters.");
        }

        if (request.Courses == null || request.Courses.Count == 0)
        {
            return ServiceResult<ProgramDetails>.Fail(400, "At least one course is required for a program.");
        }

        var normalizedCourses = new List<(string Name, long Fee)>();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var course in request.Courses)
        {
            if (course == null)
            {
                return ServiceResult<ProgramDetails>.Fail(400, "Course item cannot be null.");
            }

            var courseName = course.Name?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(courseName))
            {
                return ServiceResult<ProgramDetails>.Fail(400, "Course name cannot be empty.");
            }

            if (courseName.Length > 200)
            {
                return ServiceResult<ProgramDetails>.Fail(400, $"Course name '{courseName[..30]}...' must be at most 200 characters.");
            }

            if (course.Fee <= 0)
            {
                return ServiceResult<ProgramDetails>.Fail(400, $"Course '{courseName}' fee must be a positive whole Taka amount.");
            }

            if (!seenNames.Add(courseName))
            {
                return ServiceResult<ProgramDetails>.Fail(400, $"Duplicate course name '{courseName}' in the same program.");
            }

            normalizedCourses.Add((courseName, course.Fee));
        }

        await using var conn = await _db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            var exists = await conn.ExecuteScalarAsync<bool>(
                "SELECT EXISTS(SELECT 1 FROM programs WHERE LOWER(name) = LOWER(@Name));",
                new { Name = programName },
                tx);

            if (exists)
            {
                await tx.RollbackAsync();
                return ServiceResult<ProgramDetails>.Fail(409, $"Program '{programName}' already exists.");
            }

            var now = DateTimeOffset.UtcNow;
            var program = await conn.QuerySingleAsync<ProgramDetails>(
                @"INSERT INTO programs (name, created_at)
                  VALUES (@Name, @CreatedAt)
                  RETURNING id, name, created_at;",
                new { Name = programName, CreatedAt = now },
                tx);

            foreach (var c in normalizedCourses)
            {
                var createdCourse = await conn.QuerySingleAsync<CourseDetails>(
                    @"INSERT INTO courses (program_id, name, fee, created_at, updated_at)
                      VALUES (@ProgramId, @Name, @Fee, @Now, @Now)
                      RETURNING id, program_id, name, fee, updated_at;",
                    new { ProgramId = program.Id, Name = c.Name, Fee = c.Fee, Now = now },
                    tx);

                program.Courses.Add(createdCourse);
            }

            await tx.CommitAsync();
            await _cache.RemoveAsync(ProgramsCacheKey);

            return ServiceResult<ProgramDetails>.Ok(program, 201);
        }
        catch (PostgresException pg) when (pg.SqlState == "23505")
        {
            await tx.RollbackAsync();
            return ServiceResult<ProgramDetails>.Fail(409, $"Program '{programName}' already exists.");
        }
    }

    public async Task<List<ProgramDetails>> GetProgramsAsync()
    {
        var cached = await _cache.GetAsync<List<ProgramDetails>>(ProgramsCacheKey);
        if (cached != null)
        {
            return cached;
        }

        await using var conn = await _db.OpenConnectionAsync();

        var programs = (await conn.QueryAsync<ProgramDetails>(
            "SELECT id, name, created_at FROM programs ORDER BY id;")).ToList();

        var courses = (await conn.QueryAsync<CourseDetails>(
            "SELECT id, program_id, name, fee, updated_at FROM courses ORDER BY id;")).ToList();

        var coursesByProgram = courses.GroupBy(c => c.ProgramId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var program in programs)
        {
            if (coursesByProgram.TryGetValue(program.Id, out var list))
            {
                program.Courses = list;
            }
        }

        await _cache.SetAsync(ProgramsCacheKey, programs, TimeSpan.FromMinutes(5));
        return programs;
    }

    // Only updates courses.fee for future enrollments; existing student snapshots remain untouched.
    public async Task<ServiceResult<CourseDetails>> UpdateCourseFeeAsync(int courseId, CourseFeeUpdate request)
    {
        if (request.Fee <= 0)
        {
            return ServiceResult<CourseDetails>.Fail(400, "Course fee must be a positive whole Taka amount.");
        }

        await using var conn = await _db.OpenConnectionAsync();
        var updated = await conn.QuerySingleOrDefaultAsync<CourseDetails>(
            @"UPDATE courses
              SET fee = @Fee, updated_at = @UpdatedAt
              WHERE id = @CourseId
              RETURNING id, program_id, name, fee, updated_at;",
            new { CourseId = courseId, Fee = request.Fee, UpdatedAt = DateTimeOffset.UtcNow });

        if (updated == null)
        {
            return ServiceResult<CourseDetails>.Fail(404, "Course not found.");
        }

        await _cache.RemoveAsync(ProgramsCacheKey);
        return ServiceResult<CourseDetails>.Ok(updated);
    }
}
