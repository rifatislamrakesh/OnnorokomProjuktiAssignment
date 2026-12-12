using Dapper;
using StudentCourseManagementSystem.Data;
using StudentCourseManagementSystem.DTOs.Branch;
using StudentCourseManagementSystem.DTOs.Report;
using StudentCourseManagementSystem.Helpers;

namespace StudentCourseManagementSystem.Services;

public class ReportService(DbConnectionFactory db, RedisCacheHelper cache)
{
    private readonly DbConnectionFactory _db = db;
    private readonly RedisCacheHelper _cache = cache;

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
        bool isPastDay = bdDate < BangladeshTimeHelper.GetTodayDate();

        // Only cache completed past days so live cash reconciliation for today always reads fresh data.
        if (isPastDay)
        {
            var cached = await _cache.GetAsync<DailyCollectionReport>(cacheKey);
            if (cached != null)
            {
                return ServiceResult<DailyCollectionReport>.Ok(cached);
            }
        }

        var (startUtc, endUtc) = BangladeshTimeHelper.GetUtcRangeForBdDate(bdDate);

        // Only consider reversals that occurred before the end of this BD day so historical reports
        // remain completely immutable even if a payment is reversed on a later day.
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
              LEFT JOIN payment_reversals r ON r.payment_id = p.id AND r.reversed_at < @EndUtc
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

        if (isPastDay)
        {
            await _cache.SetAsync(cacheKey, report, TimeSpan.FromMinutes(5));
        }
        return ServiceResult<DailyCollectionReport>.Ok(report);
    }

    // Bonus feature: Total due of all students enrolled in a branch, grouped by program.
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
