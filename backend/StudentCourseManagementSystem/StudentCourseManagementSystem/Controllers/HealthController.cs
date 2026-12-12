using Dapper;
using Microsoft.AspNetCore.Mvc;
using StudentCourseManagementSystem.Data;
using StudentCourseManagementSystem.Helpers;

namespace StudentCourseManagementSystem.Controllers;

[ApiController]
[Route("health")]
public class HealthController(DbConnectionFactory db, RedisCacheHelper cache) : ControllerBase
{
    private readonly DbConnectionFactory _db = db;
    private readonly RedisCacheHelper _cache = cache;

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        bool dbOk;
        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            var check = await conn.ExecuteScalarAsync<int>("SELECT 1;");
            dbOk = check == 1;
        }
        catch
        {
            dbOk = false;
        }

        return Ok(new
        {
            status = dbOk ? "ok" : "degraded",
            backend = "dapper",
            postgres = dbOk ? "connected" : "disconnected",
            redis = _cache.IsConnected ? "connected" : "unavailable"
        });
    }
}
