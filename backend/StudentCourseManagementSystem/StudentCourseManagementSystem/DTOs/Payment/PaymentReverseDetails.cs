namespace StudentCourseManagementSystem.DTOs.Payment;

public class PaymentReverseDetails
{
    public long Id { get; set; }
    public long PaymentId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public int BranchId { get; set; }
    public string BranchName { get; set; } = string.Empty;
    public long Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset ReversedAt { get; set; }
}
