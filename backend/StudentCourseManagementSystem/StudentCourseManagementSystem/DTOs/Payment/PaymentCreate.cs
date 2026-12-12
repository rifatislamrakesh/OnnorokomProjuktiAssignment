namespace StudentCourseManagementSystem.DTOs.Payment;

public class PaymentCreate
{
    public int BranchId { get; set; }
    public long Amount { get; set; }
    public string? ReceivedAt { get; set; }
}
