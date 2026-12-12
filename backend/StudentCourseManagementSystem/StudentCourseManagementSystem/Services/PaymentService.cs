using Dapper;
using Npgsql;
using StudentCourseManagementSystem.Data;
using StudentCourseManagementSystem.DTOs.Payment;
using StudentCourseManagementSystem.Helpers;
using System.Data;

namespace StudentCourseManagementSystem.Services;

public class PaymentService(DbConnectionFactory db, RedisCacheHelper cache)
{
    private readonly DbConnectionFactory _db = db;
    private readonly RedisCacheHelper _cache = cache;

    public async Task<ServiceResult<PaymentDetails>> TakePaymentAsync(
        long studentId,
        PaymentCreate request,
        string? idempotencyKey)
    {
        if (request.BranchId <= 0)
        {
            return ServiceResult<PaymentDetails>.Fail(400, "Valid branchId is required.");
        }

        if (request.Amount <= 0)
        {
            return ServiceResult<PaymentDetails>.Fail(400, "Payment amount must be a positive whole Taka amount.");
        }

        var nowUtc = DateTimeOffset.UtcNow;
        if (!BangladeshTimeHelper.TryParseReceivedAt(request.ReceivedAt, nowUtc, out var receivedAtUtc, out var dateError))
        {
            return ServiceResult<PaymentDetails>.Fail(400, dateError!);
        }

        var cleanKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (cleanKey != null && cleanKey.Length > 100)
        {
            return ServiceResult<PaymentDetails>.Fail(400, "Idempotency-Key must be at most 100 characters.");
        }

        if (cleanKey != null)
        {
            var cached = await _cache.GetAsync<PaymentDetails>($"idem:payment:{studentId}:{cleanKey}");
            if (cached != null)
            {
                return ServiceResult<PaymentDetails>.Ok(cached, 201);
            }
        }

        await using var conn = await _db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);

        try
        {
            // Lock student row FIRST to serialize concurrent payments and reversals for the same student.
            var student = await conn.QuerySingleOrDefaultAsync<LockedStudentRow>(
                "SELECT id, total_payable FROM students WHERE id = @StudentId FOR UPDATE;",
                new { StudentId = studentId },
                tx);

            if (student == null)
            {
                await tx.RollbackAsync();
                return ServiceResult<PaymentDetails>.Fail(404, "Student not found.");
            }

            // Check Idempotency-Key AFTER acquiring the student lock so simultaneous double-clicks
            // observe the committed payment instead of failing the due check with 422.
            if (cleanKey != null)
            {
                var existing = await FindPaymentByIdempotencyKeyAsync(conn, tx, cleanKey);
                if (existing != null)
                {
                    if (existing.StudentId != studentId)
                    {
                        await tx.RollbackAsync();
                        return ServiceResult<PaymentDetails>.Fail(409, "Idempotency-Key was already used for another student.");
                    }

                    long currentActivePaid = await conn.ExecuteScalarAsync<long>(
                        @"SELECT COALESCE(SUM(p.amount), 0)::BIGINT
                          FROM payments p
                          LEFT JOIN payment_reversals r ON r.payment_id = p.id
                          WHERE p.student_id = @StudentId AND r.id IS NULL;",
                        new { StudentId = studentId },
                        tx);

                    existing.RemainingDue = student.TotalPayable - currentActivePaid;
                    await tx.RollbackAsync();
                    return ServiceResult<PaymentDetails>.Ok(existing, 201);
                }
            }

            var branch = await conn.QuerySingleOrDefaultAsync<BranchRow>(
                "SELECT id, code, name FROM branches WHERE id = @BranchId;",
                new { request.BranchId },
                tx);

            if (branch == null)
            {
                await tx.RollbackAsync();
                return ServiceResult<PaymentDetails>.Fail(404, "Branch not found.");
            }

            long activePaid = await conn.ExecuteScalarAsync<long>(
                @"SELECT COALESCE(SUM(p.amount), 0)::BIGINT
                  FROM payments p
                  LEFT JOIN payment_reversals r ON r.payment_id = p.id
                  WHERE p.student_id = @StudentId AND r.id IS NULL;",
                new { StudentId = studentId },
                tx);

            long due = student.TotalPayable - activePaid;
            if (request.Amount > due)
            {
                // Reject BEFORE incrementing the receipt counter -> zero receipt number gaps.
                await tx.RollbackAsync();
                return ServiceResult<PaymentDetails>.Fail(
                    422,
                    $"Payment amount ({request.Amount} BDT) exceeds remaining due ({due} BDT).");
            }

            // Atomically increment the branch receipt counter inside this same DB transaction.
            long? nextSeq = await conn.ExecuteScalarAsync<long?>(
                @"UPDATE branch_receipt_counters
                  SET last_number = last_number + 1
                  WHERE branch_id = @BranchId
                  RETURNING last_number;",
                new { BranchId = branch.Id },
                tx);

            if (nextSeq is null or <= 0)
            {
                await tx.RollbackAsync();
                return ServiceResult<PaymentDetails>.Fail(500, "Branch receipt counter is not initialized.");
            }

            if (nextSeq.Value > 9_999_999)
            {
                await tx.RollbackAsync();
                return ServiceResult<PaymentDetails>.Fail(500, "Branch receipt sequence capacity exhausted.");
            }

            var receiptNumber = MoneyHelper.FormatReceiptNumber(branch.Code, nextSeq.Value);
            var createdAtUtc = DateTimeOffset.UtcNow;

            var paymentId = await conn.ExecuteScalarAsync<long>(
                @"INSERT INTO payments (student_id, branch_id, receipt_number, amount, received_at, created_at, idempotency_key)
                  VALUES (@StudentId, @BranchId, @ReceiptNumber, @Amount, @ReceivedAt, @CreatedAt, @IdempotencyKey)
                  RETURNING id;",
                new
                {
                    StudentId = student.Id,
                    BranchId = branch.Id,
                    ReceiptNumber = receiptNumber,
                    request.Amount,
                    ReceivedAt = receivedAtUtc,
                    CreatedAt = createdAtUtc,
                    IdempotencyKey = cleanKey
                },
                tx);

            await tx.CommitAsync();

            var response = new PaymentDetails
            {
                Id = paymentId,
                StudentId = student.Id,
                BranchId = branch.Id,
                BranchName = branch.Name,
                ReceiptNumber = receiptNumber,
                Amount = request.Amount,
                ReceivedAt = receivedAtUtc,
                CreatedAt = createdAtUtc,
                IsReversed = false,
                Reversal = null,
                RemainingDue = due - request.Amount
            };

            var bdDate = BangladeshTimeHelper.ToBdDateString(receivedAtUtc);
            await _cache.RemoveAsync($"collections:{branch.Id}:{bdDate}");

            if (cleanKey != null)
            {
                await _cache.SetAsync($"idem:payment:{studentId}:{cleanKey}", response, TimeSpan.FromMinutes(10));
            }

            return ServiceResult<PaymentDetails>.Ok(response, 201);
        }
        catch (PostgresException pg) when (pg.SqlState == "23514" && pg.ConstraintName == "chk_receipt_counter_range")
        {
            await tx.RollbackAsync();
            return ServiceResult<PaymentDetails>.Fail(500, "Branch receipt sequence capacity exhausted.");
        }
        catch (PostgresException pg) when (pg.SqlState == "23505")
        {
            await tx.RollbackAsync();

            if (cleanKey != null)
            {
                var existing = await FindPaymentByIdempotencyKeyAsync(conn, null, cleanKey);
                if (existing != null)
                {
                    if (existing.StudentId != studentId)
                    {
                        return ServiceResult<PaymentDetails>.Fail(409, "Idempotency-Key was already used for another student.");
                    }
                    return ServiceResult<PaymentDetails>.Ok(existing, 201);
                }
            }

            return ServiceResult<PaymentDetails>.Fail(409, "Duplicate payment request detected.");
        }
    }

    public async Task<ServiceResult<PaymentReverseDetails>> ReversePaymentAsync(
        long paymentId,
        PaymentReverse request,
        string? idempotencyKey)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(reason))
        {
            return ServiceResult<PaymentReverseDetails>.Fail(400, "Reversal reason is required.");
        }

        var cleanKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (cleanKey != null && cleanKey.Length > 100)
        {
            return ServiceResult<PaymentReverseDetails>.Fail(400, "Idempotency-Key must be at most 100 characters.");
        }

        if (cleanKey != null)
        {
            var cached = await _cache.GetAsync<PaymentReverseDetails>($"idem:reversal:{paymentId}:{cleanKey}");
            if (cached != null)
            {
                return ServiceResult<PaymentReverseDetails>.Ok(cached, 201);
            }
        }

        await using var conn = await _db.OpenConnectionAsync();

        var studentId = await conn.QuerySingleOrDefaultAsync<long?>(
            "SELECT student_id FROM payments WHERE id = @PaymentId;",
            new { PaymentId = paymentId });

        if (studentId == null)
        {
            return ServiceResult<PaymentReverseDetails>.Fail(404, "Payment not found.");
        }

        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted);

        try
        {
            // Lock student row FIRST (same lock order as TakePaymentAsync -> no deadlocks).
            await conn.ExecuteScalarAsync<long>(
                "SELECT id FROM students WHERE id = @StudentId FOR UPDATE;",
                new { StudentId = studentId.Value },
                tx);

            // Check Idempotency-Key AFTER acquiring the student lock so simultaneous double-clicks
            // observe the committed reversal instead of failing with 409.
            if (cleanKey != null)
            {
                var existingReversal = await FindReversalByIdempotencyKeyAsync(conn, tx, cleanKey);
                if (existingReversal != null)
                {
                    await tx.RollbackAsync();
                    if (existingReversal.PaymentId != paymentId)
                    {
                        return ServiceResult<PaymentReverseDetails>.Fail(409, "Idempotency-Key was already used for another payment.");
                    }
                    return ServiceResult<PaymentReverseDetails>.Ok(existingReversal, 201);
                }
            }

            var payment = await conn.QuerySingleOrDefaultAsync<LockedPaymentRow>(
                @"SELECT p.id, p.branch_id, b.name AS branch_name, p.receipt_number, p.amount
                  FROM payments p
                  INNER JOIN branches b ON b.id = p.branch_id
                  WHERE p.id = @PaymentId
                  FOR UPDATE OF p;",
                new { PaymentId = paymentId },
                tx);

            if (payment == null)
            {
                await tx.RollbackAsync();
                return ServiceResult<PaymentReverseDetails>.Fail(404, "Payment not found.");
            }

            var alreadyReversed = await conn.ExecuteScalarAsync<bool>(
                "SELECT EXISTS(SELECT 1 FROM payment_reversals WHERE payment_id = @PaymentId);",
                new { PaymentId = paymentId },
                tx);

            if (alreadyReversed)
            {
                await tx.RollbackAsync();
                return ServiceResult<PaymentReverseDetails>.Fail(409, "This payment has already been reversed.");
            }

            var reversedAtUtc = DateTimeOffset.UtcNow;

            // Reversal is recorded against the ORIGINAL payment's branch on today's BD date.
            var reversalId = await conn.ExecuteScalarAsync<long>(
                @"INSERT INTO payment_reversals (payment_id, branch_id, amount, reason, reversed_at, idempotency_key)
                  VALUES (@PaymentId, @BranchId, @Amount, @Reason, @ReversedAt, @IdempotencyKey)
                  RETURNING id;",
                new
                {
                    PaymentId = payment.Id,
                    BranchId = payment.BranchId,
                    payment.Amount,
                    Reason = reason,
                    ReversedAt = reversedAtUtc,
                    IdempotencyKey = cleanKey
                },
                tx);

            await tx.CommitAsync();

            var response = new PaymentReverseDetails
            {
                Id = reversalId,
                PaymentId = payment.Id,
                ReceiptNumber = payment.ReceiptNumber,
                BranchId = payment.BranchId,
                BranchName = payment.BranchName,
                Amount = payment.Amount,
                Reason = reason,
                ReversedAt = reversedAtUtc
            };

            var bdDate = BangladeshTimeHelper.ToBdDateString(reversedAtUtc);
            await _cache.RemoveAsync($"collections:{payment.BranchId}:{bdDate}");

            if (cleanKey != null)
            {
                await _cache.SetAsync($"idem:reversal:{paymentId}:{cleanKey}", response, TimeSpan.FromMinutes(10));
            }

            return ServiceResult<PaymentReverseDetails>.Ok(response, 201);
        }
        catch (PostgresException pg) when (pg.SqlState == "23505")
        {
            await tx.RollbackAsync();

            if (cleanKey != null)
            {
                var existingReversal = await FindReversalByIdempotencyKeyAsync(conn, null, cleanKey);
                if (existingReversal != null)
                {
                    if (existingReversal.PaymentId != paymentId)
                    {
                        return ServiceResult<PaymentReverseDetails>.Fail(409, "Idempotency-Key was already used for another payment.");
                    }
                    return ServiceResult<PaymentReverseDetails>.Ok(existingReversal, 201);
                }
            }

            return ServiceResult<PaymentReverseDetails>.Fail(409, "This payment has already been reversed.");
        }
    }

    private static async Task<PaymentDetails?> FindPaymentByIdempotencyKeyAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction? tx,
        string key)
    {
        return await conn.QuerySingleOrDefaultAsync<PaymentDetails>(
            @"SELECT
                  p.id,
                  p.student_id,
                  p.branch_id,
                  b.name AS branch_name,
                  p.receipt_number,
                  p.amount,
                  p.received_at,
                  p.created_at,
                  (r.id IS NOT NULL) AS is_reversed
              FROM payments p
              INNER JOIN branches b ON b.id = p.branch_id
              LEFT JOIN payment_reversals r ON r.payment_id = p.id
              WHERE p.idempotency_key = @Key;",
            new { Key = key },
            tx);
    }

    private static async Task<PaymentReverseDetails?> FindReversalByIdempotencyKeyAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction? tx,
        string key)
    {
        return await conn.QuerySingleOrDefaultAsync<PaymentReverseDetails>(
            @"SELECT
                  r.id,
                  r.payment_id,
                  p.receipt_number,
                  r.branch_id,
                  b.name AS branch_name,
                  r.amount,
                  r.reason,
                  r.reversed_at
              FROM payment_reversals r
              INNER JOIN payments p ON p.id = r.payment_id
              INNER JOIN branches b ON b.id = r.branch_id
              WHERE r.idempotency_key = @Key;",
            new { Key = key },
            tx);
    }

    private class LockedStudentRow
    {
        public long Id { get; set; }
        public long TotalPayable { get; set; }
    }

    private class BranchRow
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }

    private class LockedPaymentRow
    {
        public long Id { get; set; }
        public int BranchId { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public string ReceiptNumber { get; set; } = string.Empty;
        public long Amount { get; set; }
    }
}
