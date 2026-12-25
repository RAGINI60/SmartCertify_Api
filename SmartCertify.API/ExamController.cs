using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartCertify.Application;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;

namespace SmartCertify.API;

[Route("api/exams")]
[ApiController]
[Authorize]
public class ExamController(IExamService exams) : ControllerBase
{
    // [Authorize] guarantees the claim exists
    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPost]                                            // start (or resume) an exam for a course
    public async Task<ActionResult<ExamSessionDto>> Start([FromBody] StartExamDto dto, CancellationToken ct)
        => Ok(await exams.StartAsync(UserId, dto.CourseId, ct));

    [HttpGet]                                             // my exam history
    public async Task<ActionResult<List<ExamSummaryDto>>> History(CancellationToken ct)
        => Ok(await exams.GetHistoryAsync(UserId, ct));

    [HttpGet("{examId:int}")]                             // the exam being taken (no answers)
    public async Task<ActionResult<ExamSessionDto>> Get(int examId, CancellationToken ct)
        => Ok(await exams.GetSessionAsync(UserId, examId, ct));

    [HttpPut("{examId:int}/questions/{examQuestionId:int}")]
    public async Task<IActionResult> SaveAnswer(int examId, int examQuestionId, [FromBody] SaveAnswerDto dto, CancellationToken ct)
    {
        await exams.SaveAnswerAsync(UserId, examId, examQuestionId, dto, ct);
        return NoContent();
    }

    [HttpPost("{examId:int}/submit")]
    public async Task<ActionResult<ExamResultDto>> Submit(int examId, CancellationToken ct)
        => Ok(await exams.SubmitAsync(UserId, examId, ct));

    [HttpGet("{examId:int}/result")]
    public async Task<ActionResult<ExamResultDto>> Result(int examId, CancellationToken ct)
        => Ok(await exams.GetResultAsync(UserId, examId, ct));
}