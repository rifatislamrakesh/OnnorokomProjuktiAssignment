using Npgsql;

namespace StudentCourseManagementSystem.Data;

public class DbConnectionFactory(string connectionString)
{
    private readonly string _connectionString = connectionString;

    public async Task<NpgsqlConnection> OpenConnectionAsync()
    {
        var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync();
        return conn;
    }
}
