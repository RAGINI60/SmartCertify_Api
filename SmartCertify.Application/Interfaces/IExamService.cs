using SmartCertify.Application.DTOs;

namespace SmartCertify.Application;

public interface IExamService
{
    Task<ExamSessionDto> StartAsync(Guid userId, int courseId, CancellationToken ct);
    Task<ExamSessionDto> GetSessionAsync(Guid userId, int examId, CancellationToken ct);
    Task SaveAnswerAsync(Guid userId, int examId, int examQuestionId, SaveAnswerDto dto, CancellationToken ct);
    Task<ExamResultDto> SubmitAsync(Guid userId, int examId, CancellationToken ct);
    Task<ExamResultDto> GetResultAsync(Guid userId, int examId, CancellationToken ct);
    Task<List<ExamSummaryDto>> GetHistoryAsync(Guid userId, CancellationToken ct);
}
