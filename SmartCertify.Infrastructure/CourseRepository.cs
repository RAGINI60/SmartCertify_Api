using Microsoft.EntityFrameworkCore;
using SmartCertify.Application.DTOs;
using SmartCertify.Domain.Models;
using SmartCertify.Infrastructure;

namespace SmartCertify.Infrastructure.Repositories;
public class CourseRepository : ICourseRepository
{
    
   private readonly SmartCertifyContext _smartCertifyDbContext;
   public CourseRepository(SmartCertifyContext smartCertifyDbContext)
    {
        this._smartCertifyDbContext = smartCertifyDbContext;
    }

    public async Task AddCourseAsync(Course course)
    {
        await _smartCertifyDbContext.Courses.AddAsync(course);
        await _smartCertifyDbContext.SaveChangesAsync();
    }

    public async Task DeleteCourseAsync(Course course)
    {
       _smartCertifyDbContext.Courses.Remove(course);
        await _smartCertifyDbContext.SaveChangesAsync();
        
    }

    public async Task<IEnumerable<Course>> GetAllCourses()
    {
        return await _smartCertifyDbContext.Courses.Include(c => c.Questions).ToListAsync();
    }
     

    public async Task<Course?> GetCourseByIdAsync(int courseId)
    {
        return await _smartCertifyDbContext.Courses.FindAsync(courseId);
    }

    public Task<bool> HasQuestionsAsync(int courseId)
    {
        return _smartCertifyDbContext.Courses.AnyAsync(c => c.CourseId == courseId && c.Questions.Any());   
    }

    public async Task<bool> IsTitleDuplicateAsync(string title)
    {
       return await _smartCertifyDbContext.Courses.AnyAsync(c=>c.Title==title);
  
    }

    public Task UpdateCourseAsync(Course course)
    {
        _smartCertifyDbContext.Courses.Update(course);
        return _smartCertifyDbContext.SaveChangesAsync();
    }

    public async Task UpdateDescriptionAsync(Course courseid, string newDescription)
    {
      var course= await _smartCertifyDbContext.Courses.FindAsync(courseid);
        if (course == null)
        {
            throw new KeyNotFoundException("Given Course not found");
        }

        course.Description= newDescription;
        await _smartCertifyDbContext.SaveChangesAsync();
    }

    
   
}    
       