using System;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;
using SmartCertify.Domain.Models;

namespace SmartCertify.Infrastructure;

public class QuestionRepository : IQuestionRepository
{   
    private readonly SmartCertifyContext _context;
    private readonly IMapper mapper;
    public QuestionRepository(SmartCertifyContext dbContext,IMapper mapper)
    {
        _context = dbContext;
        mapper = mapper;
    }
    public async Task<Question> AddQuestionAsync(Question question)
    {
        _context.Questions.Add(question);
        await _context.SaveChangesAsync();
         return question;
    }

    public async Task DeleteQuestionAsync(Question question)
    {  
        // we need to delete the choices fristly for the given question then lastly delete the question itself
        var choices = await _context.Choices.Where(c => c.QuestionId == question.QuestionId).ToListAsync();
        _context.Choices.RemoveRange(choices);

        _context.Questions.Remove(question);
        await _context.SaveChangesAsync();
    }

    public async Task<IEnumerable<Question>> GetAllQuestionsAsync()
    {
        return await _context.Questions.Include(q=>q.Choices).ToListAsync();
    }

    public async Task<Question?> GetQuestionByIdAsync(int questionId)
    {
        return await _context.Questions.Include(q=>q.Choices).FirstOrDefaultAsync(q=>q.QuestionId==questionId);
    }

    public Task<bool> HasQuestionsAsync(int courseId)
    {
        return _context.Questions.AnyAsync(q => q.CourseId == courseId);
    }

    public Task UpdateQuestionAndChoicesAsync(int id, QuestionDto dto)
    {
        throw new NotImplementedException();
    }

    public async Task UpdateQuestionAsync(Question question)
    {
        // The question is already tracked (loaded via GetQuestionByIdAsync), so saving picks up the changes.
        await _context.SaveChangesAsync();
    }

    
}
