using System;
using SmartCertify.Application.DTOs;
using SmartCertify.Domain.Models;

namespace SmartCertify.Application.Interfaces;

public interface IQuestionRepository
{
    Task<IEnumerable<Question>> GetAllQuestionsAsync();
    Task<Question?> GetQuestionByIdAsync(int questionId);
    Task<Question> AddQuestionAsync(Question question);

    Task UpdateQuestionAsync(Question question);
    Task DeleteQuestionAsync(Question question);

    Task<bool> HasQuestionsAsync(int courseId);
    Task UpdateQuestionAndChoicesAsync(int id, QuestionDto dto);
}
