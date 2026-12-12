namespace StudentCourseManagementSystem.DTOs.Report;

public class DailyCollectionReversalItem
{
    public long ReversalId { get; set; }
    public long PaymentId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public long StudentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public long Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset ReversedAt { get; set; }
    public DateTimeOffset OriginalReceivedAt { get; set; }
}
