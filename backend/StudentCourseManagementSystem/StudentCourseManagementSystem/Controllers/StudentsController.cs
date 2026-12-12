using Microsoft.AspNetCore.Mvc;
using StudentCourseManagementSystem.DTOs.Student;
using StudentCourseManagementSystem.Services;

namespace StudentCourseManagementSystem.Controllers;

[ApiController]
public class StudentsController(StudentService studentService) : ControllerBase
{
    private readonly StudentService _studentService = studentService;

    [HttpPost("/students")]
    public async Task<IActionResult> Enroll([FromBody] StudentCreate request)
    {
        var result = await _studentService.EnrollStudentAsync(request);
        if (!result.Success)
        {
            return StatusCode(result.StatusCode, new { error = result.Error });
        }

        return StatusCode(result.StatusCode, result.Data);
    }

    [HttpGet("/students")]
    public async Task<IActionResult> GetAll([FromQuery] string? search)
    {
        var students = await _studentService.GetStudentsAsync(search);
        return Ok(students);
    }

    [HttpGet("/students/{studentId:long}")]
    public async Task<IActionResult> GetDetails(long studentId)
    {
        var result = await _studentService.GetStudentDetailsAsync(studentId);
        if (!result.Success)
        {
            return StatusCode(result.StatusCode, new { error = result.Error });
        }

        return Ok(result.Data);
    }
}
