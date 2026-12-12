using Npgsql;

namespace StudentCourseManagementSystem.Helpers;

public class DbConnectionHelper
{
    public static string GetPostgresConnectionString(IConfiguration config)
    {
        var envUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
        var raw = !string.IsNullOrWhiteSpace(envUrl)
            ? envUrl
            : config.GetConnectionString("DefaultConnection")
              ?? "Host=localhost;Port=5432;Database=student_course_management_system;Username=postgres;Password=postgres";

        return NormalizePostgresConnectionString(raw);
    }

    public static string GetRedisConnectionString(IConfiguration config)
    {
        var envUrl = Environment.GetEnvironmentVariable("REDIS_URL");
        var raw = !string.IsNullOrWhiteSpace(envUrl)
            ? envUrl
            : config.GetConnectionString("Redis") ?? "localhost:6379";

        raw = raw.Trim();
        if (raw.StartsWith("redis://", StringComparison.OrdinalIgnoreCase))
        {
            var uri = new Uri(raw);
            var hostPort = $"{uri.Host}:{(uri.Port > 0 ? uri.Port : 6379)}";
            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                var parts = uri.UserInfo.Split(':');
                var password = parts.Length > 1 ? parts[1] : parts[0];
                return $"{hostPort},password={password},abortConnect=false";
            }
            return $"{hostPort},abortConnect=false";
        }

        if (!raw.Contains("abortConnect", StringComparison.OrdinalIgnoreCase))
        {
            raw += ",abortConnect=false";
        }

        return raw;
    }

    public static string NormalizePostgresConnectionString(string raw)
    {
        raw = raw.Trim();
        if (!raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return raw;
        }

        var uri = new Uri(raw);
        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty
        };

        return builder.ConnectionString;
    }
}
