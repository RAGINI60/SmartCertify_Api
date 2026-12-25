using System;
using SmartCertify.Domain.Models;

namespace SmartCertify.Application;

public interface IExamRepository
{
    Task<bool> CourseExistsAsync(int courseId, CancellationToken ct);
    Task<List<int>> GetRandomQuestionIdsAsync(int courseId, int count, CancellationToken ct);
    Task<Exam?> GetInProgressAsync(Guid userId, int courseId, CancellationToken ct);
    Task<Exam?> GetWithQuestionsAsync(int examId, CancellationToken ct);
    Task<List<Exam>> GetByUserAsync(Guid userId, CancellationToken ct);
    Task AddAsync(Exam exam, CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);

}
