using Microsoft.AspNetCore.Mvc;
using StudentCourseManagementSystem.DTOs.Course;
using StudentCourseManagementSystem.DTOs.ProgramForStudents;
using StudentCourseManagementSystem.Services;

namespace StudentCourseManagementSystem.Controllers;

[ApiController]
public class ProgramsController(ProgramService programService) : ControllerBase
{
    private readonly ProgramService _programService = programService;

    [HttpPost("/programs")]
    public async Task<IActionResult> Create([FromBody] ProgramCreate request)
    {
        var result = await _programService.CreateProgramAsync(request);
        if (!result.Success)
        {
            return StatusCode(result.StatusCode, new { error = result.Error });
        }

        return StatusCode(result.StatusCode, result.Data);
    }

    [HttpGet("/programs")]
    public async Task<IActionResult> GetAll()
    {
        var programs = await _programService.GetProgramsAsync();
        return Ok(programs);
    }

    [HttpPatch("/courses/{courseId:int}")]
    public async Task<IActionResult> UpdateCourseFee(int courseId, [FromBody] CourseFeeUpdate request)
    {
        var result = await _programService.UpdateCourseFeeAsync(courseId, request);
        if (!result.Success)
        {
            return StatusCode(result.StatusCode, new { error = result.Error });
        }

        return Ok(result.Data);
    }
}
