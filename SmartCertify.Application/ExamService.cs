using Microsoft.Extensions.Options;
using SmartCertify.Application.DTOs;
using SmartCertify.Domain.Models;
using static SmartCertify.Application.Exceptions.AppExceptions;

namespace SmartCertify.Application;

public class ExamService(IExamRepository repo, IOptions<ExamOptions> options) : IExamService
{
    private readonly ExamOptions _opt = options.Value;

    public async Task<List<ExamSummaryDto>> GetHistoryAsync(Guid userId, CancellationToken ct)
    =>
        (await repo.GetByUserAsync(userId,ct)).Select(e=>FillSummary(e,new ExamSummaryDto())).ToList();
    

    public async Task<ExamResultDto> GetResultAsync(Guid userId, int examId, CancellationToken ct)
    {
        var exam=await LoadOwnedAsync(userId,examId,ct);
        await FinishIfExpiredAsync(exam,ct);

        if (exam.Status != ExamStatus.Completed)
            throw new BadRequestException("Submit the exam to see your result.");
        return ToResult(exam);
        
    }

    public async Task<ExamSessionDto> GetSessionAsync(Guid userId, int examId, CancellationToken ct)
    {
        var exam= await LoadOwnedAsync(userId,examId,ct);
        await FinishIfExpiredAsync(exam,ct);
        return ToSession(exam);
    }

    public async Task SaveAnswerAsync(Guid userId, int examId, int examQuestionId, SaveAnswerDto dto, CancellationToken ct)
    {

        var exam= await LoadOwnedAsync(userId,examId,ct);
        if (exam.Status != ExamStatus.InProgress)
        {
            // The Angular page looks for "already been submitted" to jump to the result
            throw new BadRequestException("This exam has already been submitted.");
        }
        if(await FinishIfExpiredAsync(exam, ct))
        {
            // The Angular page looks for "Time is up" to jump to the result
            throw new BadRequestException("Time is up. Your exam was submitted automatically.");
        }

        var eq = exam.ExamQuestions.FirstOrDefault(q => q.ExamQuestionId == examQuestionId)
        ?? throw new NotFoundException("That question is not part of this exam.");

         if (dto.SelectedChoiceId is int choiceId && !eq.Question.Choices.Any(c => c.ChoiceId == choiceId))
            throw new BadRequestException("That choice does not belong to this question.");

        eq.SelectedChoiceId = dto.SelectedChoiceId;
        eq.ReviewLater = dto.ReviewLater;
        await repo.SaveChangesAsync(ct);
        
    }

    public async Task<ExamSessionDto> StartAsync(Guid userId, int courseId, CancellationToken ct)
    {   

        //firstly finish the unfinished task instead of creating new one 
        var existing=await repo.GetInProgressAsync(userId,courseId,ct);
        if(existing is not null)
        {
            if(!IsExpired(existing)) return ToSession(existing);
            Finish(existing);
            await repo.SaveChangesAsync(ct);
        }
       
       if(!await repo.CourseExistsAsync(courseId,ct))
       throw new NotFoundException($"Course {courseId} was not found");

       var questionsIds=await repo.GetRandomQuestionIdsAsync(courseId,_opt.QuestionsPerExam,ct);
        if (questionsIds.Count == 0)
        {
            throw new BadRequestException("This course has no test questions yet.");
        }

        var exam=new Exam
        {
            CourseId=courseId,
            UserId=userId,
            Status=ExamStatus.InProgress,
            StartedOn=DateTime.UtcNow,
            ExamQuestions=questionsIds.Select(id => new ExamQuestion{QuestionId=id,ReviewLater=false}).ToList(),
        };
        await repo.AddAsync(exam,ct);

        // Reload with Course + Questions + Choices: the new `exam` object only has QuestionIds
        var created = await repo.GetWithQuestionsAsync(exam.ExamId,ct)
        ?? throw new NotFoundException("Exam was not found");

        return ToSession(created);
        
    }

    public async Task<ExamResultDto> SubmitAsync(Guid userId, int examId, CancellationToken ct)
    {
        var exam = await LoadOwnedAsync(userId, examId, ct);
        if (exam.Status == ExamStatus.InProgress)               // submitting twice just returns the result
        {
            Finish(exam);
            await repo.SaveChangesAsync(ct);
        }
        return ToResult(exam);
    }
    

    private async Task<Exam> LoadOwnedAsync(Guid userId, int examId, CancellationToken ct)
    {
        var exam = await repo.GetWithQuestionsAsync(examId, ct);
        // Someone else's exam looks exactly like a missing one, so ids can't be probed
        if (exam is null || exam.UserId != userId) throw new NotFoundException("Exam was not found.");
        return exam;
    }

    private async Task<bool> FinishIfExpiredAsync(Exam exam, CancellationToken ct)
    {
        if (exam.Status != ExamStatus.InProgress || !IsExpired(exam)) return false;
        Finish(exam);
        await repo.SaveChangesAsync(ct);
        return true;
    }

    // Time limit = number of questions × SecondsPerQuestion, counted from StartedOn (stored in UTC)
    private DateTime Deadline(Exam e) => e.StartedOn.AddSeconds(e.ExamQuestions.Count * _opt.SecondsPerQuestion);

    // A little grace time so a last answer sent just before 0:00 still counts
    private bool IsExpired(Exam e) => DateTime.UtcNow > Deadline(e).AddSeconds(_opt.GraceSeconds);

    /// Scores every question and closes the exam. Only the server ever decides what is correct.
    private void Finish(Exam e)
    {
        foreach (var eq in e.ExamQuestions)
            eq.IsCorrect = eq.SelectedChoiceId is int id && eq.Question.Choices.Any(c => c.ChoiceId == id && c.IsCorrect);

        e.Status = ExamStatus.Completed;
        var now = DateTime.UtcNow;
        var deadline = Deadline(e);
        e.FinishedOn = now < deadline ? now : deadline;
    }
    private ExamSessionDto ToSession(Exam e) => new()
    {
        ExamId = e.ExamId,
        CourseId = e.CourseId,
        CourseTitle = e.Course?.Title ?? "",
        Status = e.Status,
        TotalQuestions = e.ExamQuestions.Count,
        RemainingSeconds = e.Status == ExamStatus.InProgress
            ? Math.Max(0, (int)(Deadline(e) - DateTime.UtcNow).TotalSeconds) : 0,
        Questions = e.ExamQuestions.OrderBy(q => q.ExamQuestionId).Select(eq => new ExamQuestionDto
        {
            ExamQuestionId = eq.ExamQuestionId,
            QuestionText = eq.Question.QuestionText,
            IsCode = eq.Question.IsCode,
            DifficultyLevel = eq.Question.DifficultyLevel,
            SelectedChoiceId = eq.SelectedChoiceId,
            ReviewLater = eq.ReviewLater ?? false,
            Choices = eq.Question.Choices.OrderBy(c => c.ChoiceId)
                .Select(c => new ChoiceDto { ChoiceId = c.ChoiceId, ChoiceText = c.ChoiceText, IsCode = c.IsCode })
                .ToList(),
        }).ToList(),
    };

    private ExamResultDto ToResult(Exam e)
    {
        var result = FillSummary(e, new ExamResultDto());
        result.PassPercent = _opt.PassPercent;
        result.Questions = e.ExamQuestions.OrderBy(q => q.ExamQuestionId).Select(eq => new ExamReviewItemDto
        {
            QuestionText = eq.Question.QuestionText,
            IsCode = eq.Question.IsCode,
            SelectedChoiceId = eq.SelectedChoiceId,
            IsCorrect = eq.IsCorrect == true,
            Choices = eq.Question.Choices.OrderBy(c => c.ChoiceId).Select(c => new ReviewChoiceDto
            {
                ChoiceId = c.ChoiceId, ChoiceText = c.ChoiceText, IsCode = c.IsCode, IsCorrect = c.IsCorrect,
            }).ToList(),
        }).ToList();
        return result;
    }

    private T FillSummary<T>(Exam e, T dto) where T : ExamSummaryDto
    {
        var total = e.ExamQuestions.Count;
        var correct = e.ExamQuestions.Count(q => q.IsCorrect == true);
        dto.ExamId = e.ExamId;
        dto.CourseId = e.CourseId;
        dto.CourseTitle = e.Course?.Title ?? "";
        dto.Status = e.Status;
        dto.StartedOn = DateTime.SpecifyKind(e.StartedOn, DateTimeKind.Utc);   // so JSON gets a "Z" and the browser converts to IST
        dto.FinishedOn = e.FinishedOn is DateTime f ? DateTime.SpecifyKind(f, DateTimeKind.Utc) : null;
        dto.TotalQuestions = total;
        dto.CorrectAnswers = correct;
        dto.ScorePercent = total == 0 ? 0 : (int)Math.Round(100.0 * correct / total);
        dto.Passed = e.Status == ExamStatus.Completed && dto.ScorePercent >= _opt.PassPercent;
        return dto;
    }
}
