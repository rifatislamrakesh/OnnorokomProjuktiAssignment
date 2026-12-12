namespace StudentCourseManagementSystem.DTOs.Student;

public class StudentCreate
{
    public string Name { get; set; } = string.Empty;
    public string Mobile { get; set; } = string.Empty;
    public int BranchId { get; set; }
    public int ProgramId { get; set; }
    public List<int> CourseIds { get; set; } = new();
    public decimal DiscountPercent { get; set; } = 0m;
}
