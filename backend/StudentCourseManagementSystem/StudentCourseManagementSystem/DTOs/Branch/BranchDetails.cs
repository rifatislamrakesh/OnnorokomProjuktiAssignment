namespace StudentCourseManagementSystem.DTOs.Branch;

public class BranchDetails
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
