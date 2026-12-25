using System;
using AutoMapper;
using SmartCertify.Application.DTOs;
using SmartCertify.Domain.Models;

namespace SmartCertify.Application;

public class ProfileMapping :Profile
{
public ProfileMapping()
    {
        CreateMap<Course, CourseDto>()
            .ForMember(d => d.QuestionCount, o => o.MapFrom(s => s.Questions.Count))
            .ForMember(d => d.QuestionsAvailable, o => o.MapFrom(s => s.Questions.Count > 0))
            .ReverseMap();
        CreateMap< CreateCourseDto,Course>().ForAllMembers(
            opts => opts.Condition((src, dest, srcMember) => srcMember != null));
        CreateMap<UpdateCourseDto,Course>().ForAllMembers(
            opts => opts.Condition((src, dest, srcMember) => srcMember != null));

        CreateMap<Question, QuestionDto>();
        CreateMap<Choice, ChoiceDto>();
        CreateMap<CreateQuestionDto, Question>();
        CreateMap<UpdateQuestionDto, Question>().ForAllMembers(
            opts => opts.Condition((src, dest, srcMember) => srcMember != null));
        
    }
}
