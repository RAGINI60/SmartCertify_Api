using Microsoft.EntityFrameworkCore;
using SmartCertify.Application;
using SmartCertify.Domain.Models;

namespace SmartCertify.Infrastructure;

public class ExamRepository(SmartCertifyContext context) : IExamRepository
{
    public async Task AddAsync(Exam exam, CancellationToken ct)
    {
        context.Exams.Add(exam);                    // ExamQuestions are saved with it
        await context.SaveChangesAsync(ct);
    }

    public Task<bool> CourseExistsAsync(int courseId, CancellationToken ct) =>
        context.Courses.AnyAsync(c => c.CourseId == courseId, ct);

    public Task<List<Exam>> GetByUserAsync(Guid userId, CancellationToken ct) =>
        context.Exams
            .AsNoTracking()                         // read-only list
            .Include(e => e.Course)
            .Include(e => e.ExamQuestions)          // only for the counts; questions aren't needed
            .Where(e => e.UserId == userId)
            .OrderByDescending(e => e.StartedOn)
            .ToListAsync(ct);

    public Task<Exam?> GetInProgressAsync(Guid userId, int courseId, CancellationToken ct) =>
        FullExam().FirstOrDefaultAsync(e => e.UserId == userId
                                         && e.CourseId == courseId
                                         && e.Status == ExamStatus.InProgress, ct);

    // Random order in SQL (NEWID()); skips questions that have no correct choice
    public Task<List<int>> GetRandomQuestionIdsAsync(int courseId, int count, CancellationToken ct) =>
        context.Questions
            .Where(q => q.CourseId == courseId && q.Choices.Any(c => c.IsCorrect))
            .OrderBy(q => Guid.NewGuid())
            .Select(q => q.QuestionId)
            .Take(count)
            .ToListAsync(ct);

    public Task<Exam?> GetWithQuestionsAsync(int examId, CancellationToken ct) =>
        FullExam().FirstOrDefaultAsync(e => e.ExamId == examId, ct);

    public Task SaveChangesAsync(CancellationToken ct) => context.SaveChangesAsync(ct);

    // Exam + course + its questions + their choices (tracked, because the service updates answers)
    private IQueryable<Exam> FullExam() =>
        context.Exams
            .Include(e => e.Course)
            .Include(e => e.ExamQuestions).ThenInclude(eq => eq.Question).ThenInclude(q => q.Choices)
            .AsSplitQuery();
}
