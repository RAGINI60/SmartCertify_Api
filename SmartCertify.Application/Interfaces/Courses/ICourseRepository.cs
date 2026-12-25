using SmartCertify.Application.DTOs;
using SmartCertify.Domain.Models;

public interface ICourseRepository
{  
    Task<IEnumerable<Course>> GetAllCourses();
    Task<Course?> GetCourseByIdAsync(int courseId);
    Task AddCourseAsync(Course course);
    Task UpdateCourseAsync(Course course);
    Task DeleteCourseAsync(Course course);
    Task UpdateDescriptionAsync(Course courseid, string newDescription);

    Task<bool> IsTitleDuplicateAsync(String title); 

    Task<bool> HasQuestionsAsync(int courseId);
}       