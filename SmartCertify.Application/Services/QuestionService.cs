using System;
using AutoMapper;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;
using SmartCertify.Domain.Models;
using static SmartCertify.Application.Exceptions.AppExceptions;

namespace SmartCertify.Application.Services;

public class QuestionService:IQuestionService
{
private readonly IQuestionRepository _questionRepository;
 private readonly IMapper _mapper;
 public QuestionService(IQuestionRepository questionRepository, IMapper mapper)
    {
        _questionRepository = questionRepository;
        _mapper = mapper;
    }

    // public Task<QuestionDto> AddQuestionAndChoicesAsync(QuestionDto dto)
    // {
       
    // }

    public async Task<QuestionDto> AddQuestionAsync(CreateQuestionDto dto)
    {
        var question= _mapper.Map<Question>(dto);
        var created = await _questionRepository.AddQuestionAsync(question);
        return _mapper.Map<QuestionDto>(created);
    }

    public async Task DeleteQuestionAsync(int id)
    {
         var question = await _questionRepository.GetQuestionByIdAsync(id);
            if (question == null)
                throw new KeyNotFoundException("Question not found");

            await _questionRepository.DeleteQuestionAsync(question);
    }

    public async Task<IEnumerable<QuestionDto>> GetAllQuestionsAsync()
    {
        var q= await _questionRepository.GetAllQuestionsAsync();
        return _mapper.Map<IEnumerable<QuestionDto>>(q);
    }

    public async Task<QuestionDto?> GetQuestionByIdAsync(int id)
    {
           var question = await _questionRepository.GetQuestionByIdAsync(id)
        ?? throw new NotFoundException($"Question {id} was not found.");
    return _mapper.Map<QuestionDto>(question);
    }
    public Task UpdateQuestionAndChoicesAsync(int id, QuestionDto dto)
    {
        throw new NotImplementedException();
    }

    public async Task UpdateQuestionAsync(int id, UpdateQuestionDto dto)
    {
        var question= await _questionRepository.GetQuestionByIdAsync(id);

        if (question == null)
            throw new KeyNotFoundException("Question not found");

        _mapper.Map(dto, question);
        await _questionRepository.UpdateQuestionAsync(question);
    }
}
