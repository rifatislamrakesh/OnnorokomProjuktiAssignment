using StudentCourseManagementSystem.DTOs.Course;

namespace StudentCourseManagementSystem.DTOs.ProgramForStudents;

public class ProgramDetails
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public List<CourseDetails> Courses { get; set; } = new();
}
