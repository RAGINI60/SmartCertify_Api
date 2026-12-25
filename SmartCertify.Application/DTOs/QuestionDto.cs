using System;
using System.ComponentModel.DataAnnotations;

namespace SmartCertify.Application.DTOs;

public class QuestionDto
{
      public int QuestionId { get; set; }
        public int CourseId { get; set; }
        public string QuestionText { get; set; } = string.Empty;
        public string DifficultyLevel { get; set; } = string.Empty;
        public bool IsCode { get; set; }
        public bool HasMultipleAnswers { get; set; }
        public List<ChoiceDto> Choices { get; set; } = new();
}

// Sent to test takers, so it deliberately has no IsCorrect flag.
public class ChoiceDto
{
    public int ChoiceId { get; set; }
    public string ChoiceText { get; set; } = string.Empty;
    public bool IsCode { get; set; }
}

public class CreateQuestionDto
{
    [Required]
    public int CourseId { get; set; }

    [Required]
    [StringLength(500, ErrorMessage = "Question text cannot exceed 500 characters.")]
    public string QuestionText { get; set; } = string.Empty;
    [Required]
    [StringLength(100, ErrorMessage = "Difficulty level cannot exceed 100 characters.")]
    public string DifficultyLevel { get; set; } = string.Empty;
    public bool IsCode { get; set; }
    public bool HasMultipleAnswers { get; set; }
}


public class UpdateQuestionDto
{
    [StringLength(500, ErrorMessage = "Question text cannot exceed 500 characters.")]
    public string? QuestionText { get; set; }
    [StringLength(100, ErrorMessage = "Difficulty level cannot exceed 100 characters.")]
    public string? DifficultyLevel { get; set; }
    public bool? IsCode { get; set; }
    public bool? HasMultipleAnswers { get; set; }
  
}

