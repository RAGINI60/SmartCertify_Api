using System;
using AutoMapper;
using SmartCertify.Application.DTOs;
using SmartCertify.Domain.Models;
using static SmartCertify.Application.Exceptions.AppExceptions;

namespace SmartCertify.Application;

public class CouseService :ICourseService
{   
    private readonly ICourseRepository courseRepository;
    private readonly IMapper mapper;
    public CouseService(ICourseRepository courseRepository , IMapper mapper)
    {
        this.courseRepository = courseRepository;
        this.mapper = mapper;
    }
    public async Task AddCourseAsync(CreateCourseDto createCourseDto)
    { 
        // incoming is dto but we need to convert it into course as addcourseasync needs course object 
        var course=mapper.Map<Course>(createCourseDto);
        course.CreatedBy = 1;
        course.CreatedOn = DateTime.UtcNow;

         await courseRepository.AddCourseAsync(course);
    }

    public async Task DeleteCourseAsync(int courseId)
    {
          var course = await courseRepository.GetCourseByIdAsync(courseId)
        ?? throw new NotFoundException($"Course {courseId} was not found.");

        if(await courseRepository.HasQuestionsAsync(courseId))
        throw new ConflictException($"Cannot delete course {courseId} because it has associated questions. So firstly delete them first.");

         await courseRepository.DeleteCourseAsync(course);
    }

    // public async Task<IEnumerable<CourseDto>> GetAllCoursesAsync()
    // {
    //     var courses= await courseRepository.GetAllCourses();

    //     // Without automapper using ------------
    //     // return courses.Select(c => new CourseDto
    //     // {
    //     //     CourseId = c.CourseId,
    //     //     Title = c.Title,
    //     //     Description = c.Description
    //     // }).ToList();


    //     // Using Automapper //
    //     //return mapper.Map<IEnumerable<CourseDto>>(courses);

    // }
         public async Task<IEnumerable<CourseDto>> GetAllCoursesAsync()
        {
            var courses = await courseRepository.GetAllCourses();
            return mapper.Map<IEnumerable<CourseDto>>(courses);
        }
    

    public Task<bool> IsTitleDuplicateAsync(string title)
    {
        throw new NotImplementedException();
    }

    public async Task UpdateCourseAsync(int courseId, UpdateCourseDto updateCourseDto)
    {
         var course = await courseRepository.GetCourseByIdAsync(courseId);
                        if (course == null) throw new NotFoundException($"Course {courseId} was not found.");

            mapper.Map(updateCourseDto, course);
            await courseRepository.UpdateCourseAsync(course);
    }

    public async Task UpdateDescriptionAsync(int courseId, string description)
    {
        var course =await courseRepository.GetCourseByIdAsync(courseId);

        if (course == null)
        {
            throw new NotFoundException($"Course {courseId} was not found.");
        }
        course.Description = description;
        await courseRepository.UpdateCourseAsync(course);
    }

    public async Task<CourseDto?> GetCourseByIdAsync(int courseId)
    {
         var c= await courseRepository.GetCourseByIdAsync(courseId);
            if(c==null)
            {
                throw new NotFoundException($"Course {courseId} was not found.");
            }
            return mapper.Map<CourseDto>(c);
    }
}
