using Dapper;
using StudentCourseManagementSystem.Data;
using StudentCourseManagementSystem.DTOs.Course;
using StudentCourseManagementSystem.DTOs.Payment;
using StudentCourseManagementSystem.DTOs.Student;
using StudentCourseManagementSystem.Helpers;

namespace StudentCourseManagementSystem.Services;

public class StudentService
{
    private readonly DbConnectionFactory _db;

    public StudentService(DbConnectionFactory db)
    {
        _db = db;
    }

    public async Task<ServiceResult<StudentDetails>> EnrollStudentAsync(StudentCreate request)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        var mobile = request.Mobile?.Trim() ?? string.Empty;

        if (string.IsNullOrEmpty(name))
        {
            return ServiceResult<StudentDetails>.Fail(400, "Student name is required.");
        }

        if (name.Length > 200)
        {
            return ServiceResult<StudentDetails>.Fail(400, "Student name must be at most 200 characters.");
        }

        if (string.IsNullOrEmpty(mobile))
        {
            return ServiceResult<StudentDetails>.Fail(400, "Student mobile number is required.");
        }

        if (mobile.Length > 30)
        {
            return ServiceResult<StudentDetails>.Fail(400, "Student mobile number must be at most 30 characters.");
        }

        if (request.BranchId <= 0)
        {
            return ServiceResult<StudentDetails>.Fail(400, "Valid branchId is required.");
        }

        if (request.ProgramId <= 0)
        {
            return ServiceResult<StudentDetails>.Fail(400, "Valid programId is required.");
        }

        if (request.CourseIds == null || request.CourseIds.Count == 0)
        {
            return ServiceResult<StudentDetails>.Fail(400, "At least one course must be selected.");
        }

        if (request.CourseIds.Distinct().Count() != request.CourseIds.Count)
        {
            return ServiceResult<StudentDetails>.Fail(400, "Duplicate course IDs are not allowed.");
        }

        if (!MoneyHelper.IsValidDiscountPercent(request.DiscountPercent))
        {
            return ServiceResult<StudentDetails>.Fail(400, "Discount percent must be between 0 and 100 with at most 2 decimal places.");
        }

        await using var conn = await _db.OpenConnectionAsync();

        var branchName = await conn.QuerySingleOrDefaultAsync<string>(
            "SELECT name FROM branches WHERE id = @BranchId;",
            new { request.BranchId });

        if (branchName == null)
        {
            return ServiceResult<StudentDetails>.Fail(404, "Branch not found.");
        }

        var programName = await conn.QuerySingleOrDefaultAsync<string>(
            "SELECT name FROM programs WHERE id = @ProgramId;",
            new { request.ProgramId });

        if (programName == null)
        {
            return ServiceResult<StudentDetails>.Fail(404, "Program not found.");
        }

        var courses = (await conn.QueryAsync<CourseDetails>(
            @"SELECT id, program_id, name, fee, updated_at
              FROM courses
              WHERE program_id = @ProgramId AND id = ANY(@CourseIds)
              ORDER BY id;",
            new { request.ProgramId, CourseIds = request.CourseIds.ToArray() })).ToList();

        if (courses.Count != request.CourseIds.Count)
        {
            return ServiceResult<StudentDetails>.Fail(400, "One or more selected courses do not belong to the selected program.");
        }

        long totalFee = courses.Sum(c => c.Fee);
        long discountAmount = MoneyHelper.CalculateDiscount(totalFee, request.DiscountPercent);
        long totalPayable = totalFee - discountAmount;
        var enrolledAt = DateTimeOffset.UtcNow;

        await using var tx = await conn.BeginTransactionAsync();

        var studentId = await conn.ExecuteScalarAsync<long>(
            @"INSERT INTO students
                  (name, mobile, branch_id, program_id, total_fee, discount_percent, discount_amount, total_payable, enrolled_at)
              VALUES
                  (@Name, @Mobile, @BranchId, @ProgramId, @TotalFee, @DiscountPercent, @DiscountAmount, @TotalPayable, @EnrolledAt)
              RETURNING id;",
            new
            {
                Name = name,
                Mobile = mobile,
                request.BranchId,
                request.ProgramId,
                TotalFee = totalFee,
                request.DiscountPercent,
                DiscountAmount = discountAmount,
                TotalPayable = totalPayable,
                EnrolledAt = enrolledAt
            },
            tx);

        // Save immutable fee snapshot for each enrolled course.
        foreach (var course in courses)
        {
            await conn.ExecuteAsync(
                @"INSERT INTO student_courses (student_id, course_id, course_name, fee_at_enrollment)
                  VALUES (@StudentId, @CourseId, @CourseName, @FeeAtEnrollment);",
                new
                {
                    StudentId = studentId,
                    CourseId = course.Id,
                    CourseName = course.Name,
                    FeeAtEnrollment = course.Fee
                },
                tx);
        }

        await tx.CommitAsync();

        return ServiceResult<StudentDetails>.Ok(new StudentDetails
        {
            Id = studentId,
            Name = name,
            Mobile = mobile,
            BranchId = request.BranchId,
            BranchName = branchName,
            ProgramId = request.ProgramId,
            ProgramName = programName,
            TotalFee = totalFee,
            DiscountPercent = request.DiscountPercent,
            DiscountAmount = discountAmount,
            TotalPayable = totalPayable,
            TotalPaid = 0,
            Due = totalPayable,
            EnrolledAt = enrolledAt,
            Courses = courses.Select(c => new EnrolledCourse
            {
                CourseId = c.Id,
                CourseName = c.Name,
                Fee = c.Fee
            }).ToList(),
            Payments = new List<PaymentDetails>()
        }, 201);
    }

    public async Task<List<StudentListItem>> GetStudentsAsync(string? search)
    {
        await using var conn = await _db.OpenConnectionAsync();

        var sql = @"
            SELECT
                s.id,
                s.name,
                s.mobile,
                s.branch_id,
                b.name AS branch_name,
                s.program_id,
                pr.name AS program_name,
                s.total_fee,
                s.discount_percent,
                s.discount_amount,
                s.total_payable,
                COALESCE(paid.active_paid, 0)::BIGINT AS total_paid,
                (s.total_payable - COALESCE(paid.active_paid, 0))::BIGINT AS due,
                s.enrolled_at
            FROM students s
            INNER JOIN branches b ON b.id = s.branch_id
            INNER JOIN programs pr ON pr.id = s.program_id
            LEFT JOIN (
                SELECT p.student_id, COALESCE(SUM(p.amount), 0)::BIGINT AS active_paid
                FROM payments p
                LEFT JOIN payment_reversals r ON r.payment_id = p.id
                WHERE r.id IS NULL
                GROUP BY p.student_id
            ) paid ON paid.student_id = s.id";

        object? parameters = null;
        if (!string.IsNullOrWhiteSpace(search))
        {
            sql += " WHERE s.name ILIKE @Term OR s.mobile ILIKE @Term";
            parameters = new { Term = $"%{search.Trim()}%" };
        }

        sql += " ORDER BY s.id DESC;";

        return (await conn.QueryAsync<StudentListItem>(sql, parameters)).ToList();
    }

    public async Task<ServiceResult<StudentDetails>> GetStudentDetailsAsync(long studentId)
    {
        await using var conn = await _db.OpenConnectionAsync();

        var student = await conn.QuerySingleOrDefaultAsync<StudentDetails>(
            @"SELECT
                  s.id,
                  s.name,
                  s.mobile,
                  s.branch_id,
                  b.name AS branch_name,
                  s.program_id,
                  pr.name AS program_name,
                  s.total_fee,
                  s.discount_percent,
                  s.discount_amount,
                  s.total_payable,
                  s.enrolled_at
              FROM students s
              INNER JOIN branches b ON b.id = s.branch_id
              INNER JOIN programs pr ON pr.id = s.program_id
              WHERE s.id = @StudentId;",
            new { StudentId = studentId });

        if (student == null)
        {
            return ServiceResult<StudentDetails>.Fail(404, "Student not found.");
        }

        student.Courses = (await conn.QueryAsync<EnrolledCourse>(
            @"SELECT course_id, course_name, fee_at_enrollment AS fee
              FROM student_courses
              WHERE student_id = @StudentId
              ORDER BY id;",
            new { StudentId = studentId })).ToList();

        var paymentRows = (await conn.QueryAsync<PaymentWithReversalRow>(
            @"SELECT
                  p.id,
                  p.student_id,
                  p.branch_id,
                  pb.name AS branch_name,
                  p.receipt_number,
                  p.amount,
                  p.received_at,
                  p.created_at,
                  r.id AS reversal_id,
                  r.branch_id AS reversal_branch_id,
                  rb.name AS reversal_branch_name,
                  r.amount AS reversal_amount,
                  r.reason AS reversal_reason,
                  r.reversed_at
              FROM payments p
              INNER JOIN branches pb ON pb.id = p.branch_id
              LEFT JOIN payment_reversals r ON r.payment_id = p.id
              LEFT JOIN branches rb ON rb.id = r.branch_id
              WHERE p.student_id = @StudentId
              ORDER BY p.received_at DESC, p.id DESC;",
            new { StudentId = studentId })).ToList();

        student.Payments = paymentRows.Select(row => new PaymentDetails
        {
            Id = row.Id,
            StudentId = row.StudentId,
            BranchId = row.BranchId,
            BranchName = row.BranchName,
            ReceiptNumber = row.ReceiptNumber,
            Amount = row.Amount,
            ReceivedAt = row.ReceivedAt,
            CreatedAt = row.CreatedAt,
            IsReversed = row.ReversalId.HasValue,
            Reversal = row.ReversalId.HasValue
                ? new PaymentReverseDetails
                {
                    Id = row.ReversalId.Value,
                    PaymentId = row.Id,
                    ReceiptNumber = row.ReceiptNumber,
                    BranchId = row.ReversalBranchId!.Value,
                    BranchName = row.ReversalBranchName ?? string.Empty,
                    Amount = row.ReversalAmount!.Value,
                    Reason = row.ReversalReason ?? string.Empty,
                    ReversedAt = row.ReversedAt!.Value
                }
                : null
        }).ToList();

        student.TotalPaid = student.Payments.Where(p => !p.IsReversed).Sum(p => p.Amount);
        student.Due = student.TotalPayable - student.TotalPaid;

        return ServiceResult<StudentDetails>.Ok(student);
    }

    private class PaymentWithReversalRow
    {
        public long Id { get; set; }
        public long StudentId { get; set; }
        public int BranchId { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public string ReceiptNumber { get; set; } = string.Empty;
        public long Amount { get; set; }
        public DateTimeOffset ReceivedAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public long? ReversalId { get; set; }
        public int? ReversalBranchId { get; set; }
        public string? ReversalBranchName { get; set; }
        public long? ReversalAmount { get; set; }
        public string? ReversalReason { get; set; }
        public DateTimeOffset? ReversedAt { get; set; }
    }
}
