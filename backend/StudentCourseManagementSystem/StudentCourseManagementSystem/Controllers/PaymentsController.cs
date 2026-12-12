using Microsoft.AspNetCore.Mvc;
using StudentCourseManagementSystem.DTOs.Payment;
using StudentCourseManagementSystem.Services;

namespace StudentCourseManagementSystem.Controllers;

[ApiController]
public class PaymentsController : ControllerBase
{
    private readonly PaymentService _paymentService;

    public PaymentsController(PaymentService paymentService)
    {
        _paymentService = paymentService;
    }

    [HttpPost("/students/{studentId:long}/payments")]
    public async Task<IActionResult> TakePayment(long studentId, [FromBody] PaymentCreate request)
    {
        var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
        var result = await _paymentService.TakePaymentAsync(studentId, request, idempotencyKey);
        if (!result.Success)
        {
            return StatusCode(result.StatusCode, new { error = result.Error });
        }

        return StatusCode(result.StatusCode, result.Data);
    }

    [HttpPost("/payments/{paymentId:long}/reversal")]
    public async Task<IActionResult> ReversePayment(long paymentId, [FromBody] PaymentReverse request)
    {
        var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
        var result = await _paymentService.ReversePaymentAsync(paymentId, request, idempotencyKey);
        if (!result.Success)
        {
            return StatusCode(result.StatusCode, new { error = result.Error });
        }

        return StatusCode(result.StatusCode, result.Data);
    }
}
