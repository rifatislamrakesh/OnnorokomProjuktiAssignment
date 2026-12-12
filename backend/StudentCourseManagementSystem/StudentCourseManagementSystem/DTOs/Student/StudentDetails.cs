using StudentCourseManagementSystem.DTOs.Course;
using StudentCourseManagementSystem.DTOs.Payment;

namespace StudentCourseManagementSystem.DTOs.Student;

public class StudentDetails
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Mobile { get; set; } = string.Empty;
    public int BranchId { get; set; }
    public string BranchName { get; set; } = string.Empty;
    public int ProgramId { get; set; }
    public string ProgramName { get; set; } = string.Empty;
    public long TotalFee { get; set; }
    public decimal DiscountPercent { get; set; }
    public long DiscountAmount { get; set; }
    public long TotalPayable { get; set; }
    public long TotalPaid { get; set; }
    public long Due { get; set; }
    public DateTimeOffset EnrolledAt { get; set; }
    public List<EnrolledCourse> Courses { get; set; } = new();
    public List<PaymentDetails> Payments { get; set; } = new();
}
