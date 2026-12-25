namespace SmartCertify.Application.DTOs;

public class StartExamDto { public int CourseId { get; set; } }

public class SaveAnswerDto
{
    public int? SelectedChoiceId { get; set; }    // null = clear the answer
    public bool ReviewLater { get; set; }
}

/// The exam while it's being taken: never contains the correct answers.
public class ExamSessionDto
{
    public int ExamId { get; set; }
    public int CourseId { get; set; }
    public string CourseTitle { get; set; } = "";
    public string Status { get; set; } = "";
    public int TotalQuestions { get; set; }
    public int RemainingSeconds { get; set; }     // the browser counts down from this
    public List<ExamQuestionDto> Questions { get; set; } = new();
}

public class ExamQuestionDto
{
    public int ExamQuestionId { get; set; }
    public string QuestionText { get; set; } = "";
    public bool IsCode { get; set; }
    public string DifficultyLevel { get; set; } = "";
    public List<ChoiceDto> Choices { get; set; } = new();
    public int? SelectedChoiceId { get; set; }
    public bool ReviewLater { get; set; }
}

/// One row in "My exams".
public class ExamSummaryDto
{
    public int ExamId { get; set; }
    public int CourseId { get; set; }
    public string CourseTitle { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime StartedOn { get; set; }
    public DateTime? FinishedOn { get; set; }
    public int TotalQuestions { get; set; }
    public int CorrectAnswers { get; set; }
    public int ScorePercent { get; set; }
    public bool Passed { get; set; }
}

/// After submit: the summary plus every question with the correct answer.
public class ExamResultDto : ExamSummaryDto
{
    public int PassPercent { get; set; }
    public List<ExamReviewItemDto> Questions { get; set; } = new();
}

public class ExamReviewItemDto
{
    public string QuestionText { get; set; } = "";
    public bool IsCode { get; set; }
    public int? SelectedChoiceId { get; set; }
    public bool IsCorrect { get; set; }
    public List<ReviewChoiceDto> Choices { get; set; } = new();
}

public class ReviewChoiceDto
{
    public int ChoiceId { get; set; }
    public string ChoiceText { get; set; } = "";
    public bool IsCode { get; set; }
    public bool IsCorrect { get; set; }
}