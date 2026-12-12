namespace StudentCourseManagementSystem.DTOs.Report;

public class ProgramDueSummary
{
    public int ProgramId { get; set; }
    public string ProgramName { get; set; } = string.Empty;
    public int StudentCount { get; set; }
    public long TotalPayable { get; set; }
    public long TotalPaid { get; set; }
    public long TotalDue { get; set; }
}
