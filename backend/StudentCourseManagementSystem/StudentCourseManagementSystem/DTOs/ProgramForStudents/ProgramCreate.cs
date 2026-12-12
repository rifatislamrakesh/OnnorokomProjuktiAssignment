using StudentCourseManagementSystem.DTOs.Course;

namespace StudentCourseManagementSystem.DTOs.ProgramForStudents;

public class ProgramCreate
{
    public string Name { get; set; } = string.Empty;
    public List<CourseCreate> Courses { get; set; } = new();
}
