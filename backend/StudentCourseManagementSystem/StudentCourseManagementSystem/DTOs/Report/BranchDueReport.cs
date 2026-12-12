namespace StudentCourseManagementSystem.DTOs.Report;

public class BranchDueReport
{
    public int BranchId { get; set; }
    public string BranchCode { get; set; } = string.Empty;
    public string BranchName { get; set; } = string.Empty;
    public int TotalStudents { get; set; }
    public long TotalPayable { get; set; }
    public long TotalPaid { get; set; }
    public long TotalDue { get; set; }
    public List<ProgramDueSummary> Programs { get; set; } = new();
}
