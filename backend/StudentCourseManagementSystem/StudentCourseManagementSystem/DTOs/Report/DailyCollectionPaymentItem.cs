namespace StudentCourseManagementSystem.DTOs.Report;

public class DailyCollectionPaymentItem
{
    public long PaymentId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public long StudentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public string StudentMobile { get; set; } = string.Empty;
    public long Amount { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public bool IsReversed { get; set; }
}
