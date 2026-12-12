using Microsoft.AspNetCore.Mvc;
using StudentCourseManagementSystem.DTOs.Branch;
using StudentCourseManagementSystem.Services;

namespace StudentCourseManagementSystem.Controllers;

public class BranchesController(BranchService branchService) : BaseController
{
    private readonly BranchService _branchService = branchService;

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] BranchCreate request)
    {
        var result = await _branchService.CreateBranchAsync(request);
        if (!result.Success)
        {
            return StatusCode(result.StatusCode, new { error = result.Error });
        }

        return StatusCode(result.StatusCode, result.Data);
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var branches = await _branchService.GetBranchesAsync();
        return Ok(branches);
    }

    [HttpGet("{branchId:int}/collections")]
    public async Task<IActionResult> GetDailyCollection(int branchId, [FromQuery] string? date)
    {
        return Ok();
    }

    [HttpGet("{branchId:int}/due-report")]
    public async Task<IActionResult> GetDueReport(int branchId)
    {
        return Ok();
    }
}
