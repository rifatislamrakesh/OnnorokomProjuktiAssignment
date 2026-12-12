namespace StudentCourseManagementSystem.DTOs.Course;

public class CourseDetails
{
    public int Id { get; set; }
    public int ProgramId { get; set; }
    public string Name { get; set; } = string.Empty;
    public long Fee { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
