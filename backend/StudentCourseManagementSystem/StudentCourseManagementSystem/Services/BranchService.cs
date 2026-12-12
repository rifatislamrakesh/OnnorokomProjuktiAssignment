using Dapper;
using Npgsql;
using StudentCourseManagementSystem.Data;
using StudentCourseManagementSystem.DTOs.Branch;
using StudentCourseManagementSystem.DTOs.Report;
using StudentCourseManagementSystem.Helpers;

namespace StudentCourseManagementSystem.Services;

// has potential for redis caching
public class BranchService(DbConnectionFactory db, RedisCacheHelper cache, ReportService reportService)
{
    private const string BranchesCacheKey = "branches:all";
    private readonly DbConnectionFactory _db = db;
    private readonly RedisCacheHelper _cache = cache;
    private readonly ReportService _reportService = reportService;

    public async Task<ServiceResult<BranchDetails>> CreateBranchAsync(BranchCreate request)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(name))
        {
            return ServiceResult<BranchDetails>.Fail(400, "Branch name is required.");
        }

        string? requestedCode = null;
        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            var trimmedCode = request.Code.Trim();
            if (!int.TryParse(trimmedCode, out int codeNum) || codeNum < 1 || codeNum > 999)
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
                    await tx.RollbackAsync();
                    return ServiceResult<BranchDetails>.Fail(400, "Maximum branch limit (999) reached.");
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

    public async Task<ServiceResult<DailyCollectionReport>> GetDailyCollectionAsync(int branchId, string? rawDate)
    {
        if (!BangladeshTimeHelper.TryParseBdDate(rawDate, out var bdDate))
        {
            return ServiceResult<DailyCollectionReport>.Fail(400, "Invalid date format. Expected YYYY-MM-DD.");
        }

        await using var conn = await _db.OpenConnectionAsync();
        var branch = await conn.QuerySingleOrDefaultAsync<BranchDetails>(
            "SELECT id, code, name, created_at FROM branches WHERE id = @BranchId;",
            new { BranchId = branchId });

        if (branch == null)
        {
            return ServiceResult<DailyCollectionReport>.Fail(404, "Branch not found.");
        }

        var dateStr = bdDate.ToString("yyyy-MM-dd");
        var cacheKey = $"collections:{branchId}:{dateStr}";
        var cached = await _cache.GetAsync<DailyCollectionReport>(cacheKey);
        if (cached != null)
        {
            return ServiceResult<DailyCollectionReport>.Ok(cached);
        }

        var (startUtc, endUtc) = BangladeshTimeHelper.GetUtcRangeForBdDate(bdDate);

        var payments = (await conn.QueryAsync<DailyCollectionPaymentItem>(
            @"SELECT
                  p.id AS payment_id,
                  p.receipt_number,
                  p.student_id,
                  s.name AS student_name,
                  s.mobile AS student_mobile,
                  p.amount,
                  p.received_at,
                  (r.id IS NOT NULL) AS is_reversed
              FROM payments p
              INNER JOIN students s ON s.id = p.student_id
              LEFT JOIN payment_reversals r ON r.payment_id = p.id
              WHERE p.branch_id = @BranchId
                AND p.received_at >= @StartUtc
                AND p.received_at < @EndUtc
              ORDER BY p.received_at, p.id;",
            new { BranchId = branchId, StartUtc = startUtc, EndUtc = endUtc })).ToList();

        var reversals = (await conn.QueryAsync<DailyCollectionReversalItem>(
            @"SELECT
                  r.id AS reversal_id,
                  r.payment_id,
                  p.receipt_number,
                  p.student_id,
                  s.name AS student_name,
                  r.amount,
                  r.reason,
                  r.reversed_at,
                  p.received_at AS original_received_at
              FROM payment_reversals r
              INNER JOIN payments p ON p.id = r.payment_id
              INNER JOIN students s ON s.id = p.student_id
              WHERE r.branch_id = @BranchId
                AND r.reversed_at >= @StartUtc
                AND r.reversed_at < @EndUtc
              ORDER BY r.reversed_at, r.id;",
            new { BranchId = branchId, StartUtc = startUtc, EndUtc = endUtc })).ToList();

        long totalCollected = payments.Sum(p => p.Amount);
        long totalReversed = reversals.Sum(r => r.Amount);

        var report = new DailyCollectionReport
        {
            BranchId = branch.Id,
            BranchCode = branch.Code,
            BranchName = branch.Name,
            Date = dateStr,
            TimeZone = "Asia/Dhaka",
            TotalCollected = totalCollected,
            TotalReversed = totalReversed,
            NetCollection = totalCollected - totalReversed,
            PaymentCount = payments.Count,
            ReversalCount = reversals.Count,
            Payments = payments,
            Reversals = reversals
        };

        await _cache.SetAsync(cacheKey, report, TimeSpan.FromMinutes(2));
        return ServiceResult<DailyCollectionReport>.Ok(report);
    }

    public async Task<ServiceResult<BranchDueReport>> GetBranchDueReportAsync(int branchId)
    {
        await using var conn = await _db.OpenConnectionAsync();
        var branch = await conn.QuerySingleOrDefaultAsync<BranchDetails>(
            "SELECT id, code, name, created_at FROM branches WHERE id = @BranchId;",
            new { BranchId = branchId });

        if (branch == null)
        {
            return ServiceResult<BranchDueReport>.Fail(404, "Branch not found.");
        }

        var programs = (await conn.QueryAsync<ProgramDueSummary>(
            @"SELECT
                  pr.id AS program_id,
                  pr.name AS program_name,
                  COUNT(s.id)::INT AS student_count,
                  COALESCE(SUM(s.total_payable), 0)::BIGINT AS total_payable,
                  COALESCE(SUM(paid.active_paid), 0)::BIGINT AS total_paid,
                  (COALESCE(SUM(s.total_payable), 0) - COALESCE(SUM(paid.active_paid), 0))::BIGINT AS total_due
              FROM students s
              INNER JOIN programs pr ON pr.id = s.program_id
              LEFT JOIN (
                  SELECT p.student_id, COALESCE(SUM(p.amount), 0)::BIGINT AS active_paid
                  FROM payments p
                  LEFT JOIN payment_reversals r ON r.payment_id = p.id
                  WHERE r.id IS NULL
                  GROUP BY p.student_id
              ) paid ON paid.student_id = s.id
              WHERE s.branch_id = @BranchId
              GROUP BY pr.id, pr.name
              ORDER BY total_due DESC, pr.name;",
            new { BranchId = branchId })).ToList();

        long totalPayable = programs.Sum(p => p.TotalPayable);
        long totalPaid = programs.Sum(p => p.TotalPaid);

        return ServiceResult<BranchDueReport>.Ok(new BranchDueReport
        {
            BranchId = branch.Id,
            BranchCode = branch.Code,
            BranchName = branch.Name,
            TotalStudents = programs.Sum(p => p.StudentCount),
            TotalPayable = totalPayable,
            TotalPaid = totalPaid,
            TotalDue = totalPayable - totalPaid,
            Programs = programs
        });
    }
}
