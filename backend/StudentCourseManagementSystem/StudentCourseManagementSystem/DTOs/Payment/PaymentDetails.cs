namespace StudentCourseManagementSystem.DTOs.Payment;

public class PaymentDetails
{
    public long Id { get; set; }
    public long StudentId { get; set; }
    public int BranchId { get; set; }
    public string BranchName { get; set; } = string.Empty;
    public string ReceiptNumber { get; set; } = string.Empty;
    public long Amount { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public bool IsReversed { get; set; }
    public PaymentReverseDetails? Reversal { get; set; }
    public long? RemainingDue { get; set; }
}
