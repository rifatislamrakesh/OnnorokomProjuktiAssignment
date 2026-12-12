using Npgsql;

namespace StudentCourseManagementSystem.Helpers;

// ensures both the PostgreSQL database and all tables/indexes from Database/Schema.sql exist at startup.
// first time app boot will create the database and tables automatically if they don't exist yet.
// set environment variable AUTO_INIT_SCHEMA=false to disable this feature
public class SchemaInitializer
{
    public static async Task EnsureSchemaAsync(string connectionString, ILogger logger)
    {
        var autoInit = Environment.GetEnvironmentVariable("AUTO_INIT_SCHEMA");
        if (string.Equals(autoInit, "false", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await EnsureDatabaseExistsAsync(connectionString, logger);

        var schemaPath = FindSchemaFile() ?? 
            throw new FileNotFoundException($"Could not find {SchemaConstants.SchemaFileName} to initialize tables.");
        var sql = await File.ReadAllTextAsync(schemaPath);

        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        // Advisory lock prevents race conditions when multiple app instances boot simultaneously on a fresh DB.
        await using (var lockCmd = new NpgsqlCommand($"SELECT pg_advisory_xact_lock({SchemaConstants.SchemaLockId});", conn, tx))
        {
            await lockCmd.ExecuteNonQueryAsync();
        }

        await using (var cmd = new NpgsqlCommand(sql, conn, tx))
        {
            await cmd.ExecuteNonQueryAsync();
        }

        await tx.CommitAsync();
        logger.LogInformation("Database and tables verified from {Path}", schemaPath);
    }

    private static async Task EnsureDatabaseExistsAsync(string connectionString, ILogger logger)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var targetDb = builder.Database;

        if (string.IsNullOrWhiteSpace(targetDb))
        {
            return;
        }

        try
        {
            await using var testConn = new NpgsqlConnection(connectionString);
            await testConn.OpenAsync();
            return; // Database already exists if connection succeeds.
        }
        catch (PostgresException ex) when (ex.SqlState == SchemaConstants.DatabaseDoesNotExistErrorCode)
        {
            logger.LogInformation("Database '{Database}' does not exist yet. Creating it automatically...", targetDb);
        }

        // Connect to PostgreSQL's default 'postgres' maintenance database to create the target database.
        var adminBuilder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Database = "postgres"
        };

        await using var adminConn = new NpgsqlConnection(adminBuilder.ConnectionString);
        await adminConn.OpenAsync();

        await using var checkCmd = new NpgsqlCommand(
            "SELECT EXISTS(SELECT 1 FROM pg_database WHERE datname = @name);",
            adminConn);
        checkCmd.Parameters.AddWithValue("name", targetDb);

        var exists = (bool)(await checkCmd.ExecuteScalarAsync() ?? false);
        if (!exists)
        {
            var safeDbName = targetDb.Replace("\"", "\"\"");
            try
            {
                await using var createCmd = new NpgsqlCommand($"CREATE DATABASE \"{safeDbName}\";", adminConn);
                await createCmd.ExecuteNonQueryAsync();
                logger.LogInformation("Created PostgreSQL database '{Database}'.", targetDb);
            }
            catch (PostgresException ex) when (ex.SqlState is "42P04" or "23505")
            {
                logger.LogInformation("Database '{Database}' was already created concurrently.", targetDb);
            }
        }

        NpgsqlConnection.ClearAllPools();
    }

    private static string? FindSchemaFile()
    {
        var baseCandidate = Path.Combine(AppContext.BaseDirectory, SchemaConstants.SchemaFileName);
        if (File.Exists(baseCandidate))
        {
            return baseCandidate;
        }

        var current = new DirectoryInfo(Directory.GetCurrentDirectory());
        for (int i = 0; i < 6 && current != null; i++)
        {
            var candidate = Path.Combine(current.FullName, SchemaConstants.SchemaFileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
            current = current.Parent;
        }

        return null;
    }
}
