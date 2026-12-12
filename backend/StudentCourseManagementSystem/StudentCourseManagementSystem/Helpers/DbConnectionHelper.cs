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
              ?? "Host=localhost;Port=5432;Database=student_course_management_system;Username=postgres;Password=123";

        return NormalizePostgresConnectionString(raw);
    }

    public static string GetRedisConnectionString(IConfiguration config)
    {
        var envUrl = Environment.GetEnvironmentVariable("REDIS_URL");
        var raw = !string.IsNullOrWhiteSpace(envUrl)
            ? envUrl
            : config.GetConnectionString("Redis") ?? "localhost:6379";

        raw = raw.Trim();
        if (raw.StartsWith("redis://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase))
        {
            var uri = new Uri(raw);
            var options = new List<string>
            {
                $"{uri.Host}:{(uri.Port > 0 ? uri.Port : 6379)}"
            };

            if (raw.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase))
            {
                options.Add("ssl=true");
            }

            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                var parts = uri.UserInfo.Split(':', 2);
                if (parts.Length == 2)
                {
                    if (!string.IsNullOrEmpty(parts[0]))
                    {
                        options.Add($"user={Uri.UnescapeDataString(parts[0])}");
                    }
                    if (!string.IsNullOrEmpty(parts[1]))
                    {
                        options.Add($"password={Uri.UnescapeDataString(parts[1])}");
                    }
                }
                else if (!string.IsNullOrEmpty(parts[0]))
                {
                    options.Add($"password={Uri.UnescapeDataString(parts[0])}");
                }
            }

            var dbSegment = uri.AbsolutePath.Trim('/');
            if (int.TryParse(dbSegment, out int dbIndex) && dbIndex >= 0)
            {
                options.Add($"defaultDatabase={dbIndex}");
            }

            options.Add("abortConnect=false");
            return string.Join(",", options);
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
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'))
        };

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            var userInfo = uri.UserInfo.Split(':', 2);
            builder.Username = Uri.UnescapeDataString(userInfo[0]);
            if (userInfo.Length > 1)
            {
                builder.Password = Uri.UnescapeDataString(userInfo[1]);
            }
        }

        if (!string.IsNullOrEmpty(uri.Query))
        {
            var queryParams = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
            foreach (var pair in queryParams)
            {
                var kv = pair.Split('=', 2);
                var key = Uri.UnescapeDataString(kv[0]).Trim();
                var value = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]).Trim() : string.Empty;
                if (string.IsNullOrEmpty(key))
                {
                    continue;
                }

                try
                {
                    builder[key] = value;
                }
                catch (ArgumentException)
                {
                    // Ignore non-Npgsql URI query parameters.
                }
            }
        }

        return builder.ConnectionString;
    }
}
