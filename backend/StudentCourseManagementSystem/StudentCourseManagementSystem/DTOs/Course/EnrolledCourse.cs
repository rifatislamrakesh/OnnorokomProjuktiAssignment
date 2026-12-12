namespace StudentCourseManagementSystem.DTOs.Course;

public class EnrolledCourse
{
    public int CourseId { get; set; }
    public string CourseName { get; set; } = string.Empty;
    public long Fee { get; set; }
}
