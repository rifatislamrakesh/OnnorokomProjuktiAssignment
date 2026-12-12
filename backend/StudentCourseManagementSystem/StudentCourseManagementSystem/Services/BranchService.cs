using Dapper;
using Npgsql;
using StudentCourseManagementSystem.Data;
using StudentCourseManagementSystem.DTOs.Branch;
using StudentCourseManagementSystem.Helpers;

namespace StudentCourseManagementSystem.Services;

public class BranchService(DbConnectionFactory db, RedisCacheHelper cache)
{
    private const string BranchesCacheKey = "branches:all";
    private readonly DbConnectionFactory _db = db;
    private readonly RedisCacheHelper _cache = cache;

    public async Task<ServiceResult<BranchDetails>> CreateBranchAsync(BranchCreate request)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(name))
        {
            return ServiceResult<BranchDetails>.Fail(400, "Branch name is required.");
        }

        if (name.Length > 150)
        {
            return ServiceResult<BranchDetails>.Fail(400, "Branch name must be at most 150 characters.");
        }

        string? requestedCode = null;
        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            var trimmedCode = request.Code.Trim();
            if (trimmedCode.Length > 3 || !trimmedCode.All(char.IsAsciiDigit)
                || !int.TryParse(trimmedCode, out int codeNum) || codeNum < 1 || codeNum > 999)
            {
                return ServiceResult<BranchDetails>.Fail(400, "Branch code must be a number between 001 and 999.");
            }
            requestedCode = codeNum.ToString("D3");
        }

        await using var conn = await _db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            await conn.ExecuteAsync("LOCK TABLE branches IN EXCLUSIVE MODE;", transaction: tx);

            var nameExists = await conn.ExecuteScalarAsync<bool>(
                "SELECT EXISTS(SELECT 1 FROM branches WHERE LOWER(name) = LOWER(@Name));",
                new { Name = name },
                tx);

            if (nameExists)
            {
                await tx.RollbackAsync();
                return ServiceResult<BranchDetails>.Fail(409, $"Branch '{name}' already exists.");
            }

            string finalCode;
            if (requestedCode != null)
            {
                var codeExists = await conn.ExecuteScalarAsync<bool>(
                    "SELECT EXISTS(SELECT 1 FROM branches WHERE code = @Code);",
                    new { Code = requestedCode },
                    tx);

                if (codeExists)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<BranchDetails>.Fail(409, $"Branch code '{requestedCode}' is already in use.");
                }
                finalCode = requestedCode;
            }
            else
            {
                var maxCode = await conn.ExecuteScalarAsync<int>(
                    "SELECT COALESCE(MAX(code::INT), 0) FROM branches;",
                    transaction: tx);

                int nextCode = maxCode + 1;
                if (nextCode > 999)
                {
                    var freeCode = await conn.QuerySingleOrDefaultAsync<int?>(
                        @"SELECT s
                          FROM generate_series(1, 999) AS s
                          LEFT JOIN branches b ON b.code = LPAD(s::TEXT, 3, '0')
                          WHERE b.id IS NULL
                          ORDER BY s
                          LIMIT 1;",
                        transaction: tx);

                    if (freeCode == null)
                    {
                        await tx.RollbackAsync();
                        return ServiceResult<BranchDetails>.Fail(400, "Maximum branch limit (999) reached.");
                    }

                    nextCode = freeCode.Value;
                }
                finalCode = nextCode.ToString("D3");
            }

            var created = await conn.QuerySingleAsync<BranchDetails>(
                @"INSERT INTO branches (code, name, created_at)
                  VALUES (@Code, @Name, @CreatedAt)
                  RETURNING id, code, name, created_at;",
                new { Code = finalCode, Name = name, CreatedAt = DateTimeOffset.UtcNow },
                tx);

            await conn.ExecuteAsync(
                "INSERT INTO branch_receipt_counters (branch_id, last_number) VALUES (@BranchId, 0);",
                new { BranchId = created.Id },
                tx);

            await tx.CommitAsync();
            await _cache.RemoveAsync(BranchesCacheKey);

            return ServiceResult<BranchDetails>.Ok(created, 201);
        }
        catch (PostgresException pg) when (pg.SqlState == "23505")
        {
            await tx.RollbackAsync();
            return ServiceResult<BranchDetails>.Fail(409, "A branch with the same name or code already exists.");
        }
    }

    public async Task<List<BranchDetails>> GetBranchesAsync()
    {
        var cached = await _cache.GetAsync<List<BranchDetails>>(BranchesCacheKey);
        if (cached != null)
        {
            return cached;
        }

        await using var conn = await _db.OpenConnectionAsync();
        var branches = (await conn.QueryAsync<BranchDetails>(
            "SELECT id, code, name, created_at FROM branches ORDER BY code;")).ToList();

        await _cache.SetAsync(BranchesCacheKey, branches, TimeSpan.FromMinutes(5));
        return branches;
    }
}
