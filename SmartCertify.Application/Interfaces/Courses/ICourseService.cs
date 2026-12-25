using System;
using SmartCertify.Application.DTOs;

namespace SmartCertify.Application;

public interface ICourseService
{
  Task<IEnumerable<CourseDto>> GetAllCoursesAsync();
        Task<CourseDto?> GetCourseByIdAsync(int courseId);
        Task<bool> IsTitleDuplicateAsync(string title);
        Task AddCourseAsync(CreateCourseDto createCourseDto);
        Task UpdateCourseAsync(int courseId, UpdateCourseDto updateCourseDto);
        Task DeleteCourseAsync(int courseId);
        Task UpdateDescriptionAsync(int courseId, string description);
}
