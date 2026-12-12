namespace StudentCourseManagementSystem.DTOs.Report;

public class DailyCollectionReport
{
    public int BranchId { get; set; }
    public string BranchCode { get; set; } = string.Empty;
    public string BranchName { get; set; } = string.Empty;
    public string Date { get; set; } = string.Empty;
    public string TimeZone { get; set; } = "Asia/Dhaka";
    public long TotalCollected { get; set; }
    public long TotalReversed { get; set; }
    public long NetCollection { get; set; }
    public int PaymentCount { get; set; }
    public int ReversalCount { get; set; }
    public List<DailyCollectionPaymentItem> Payments { get; set; } = new();
    public List<DailyCollectionReversalItem> Reversals { get; set; } = new();
}
