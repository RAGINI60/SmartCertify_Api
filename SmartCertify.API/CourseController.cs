using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SmartCertify.Application;
using SmartCertify.Application.DTOs;

namespace SmartCertify.API
{
    [Route("api/[controller]")]
    [ApiController]
    public class CourseController : ControllerBase
    {
        private readonly ICourseService _courseService;
        private readonly IValidator<CreateCourseDto> _createCourseValidator;
        public readonly IValidator<UpdateCourseDto> _updateCourseValidator;

        public CourseController(ICourseService courseService, IValidator<CreateCourseDto> createCourseValidator, IValidator<UpdateCourseDto> updateCourseValidator)
        {
            _courseService = courseService;
            _createCourseValidator = createCourseValidator;
            _updateCourseValidator = updateCourseValidator;
        }

        [HttpGet]
        [ResponseCache(Duration = 60)]
        public async Task<IActionResult> GetAllCourses()
        {
            var courses = await _courseService.GetAllCoursesAsync();
            return Ok(courses);
        }

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> AddCourse([FromBody] CreateCourseDto createCourseDto)
        {   
            var validationResult=await _createCourseValidator.ValidateAsync(createCourseDto);
            if (!validationResult.IsValid)
            {
                return BadRequest(validationResult.Errors);
            }
            await _courseService.AddCourseAsync(createCourseDto);
            return CreatedAtAction(nameof(GetCourseById), new { id = createCourseDto.Title }, createCourseDto);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetCourseById(int id)
        {
            var course = await _courseService.GetCourseByIdAsync(id);
            return course==null? NotFound():Ok(course);
        }

        [HttpPut("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateCourse(int id, [FromBody] UpdateCourseDto updateCourseDto)
        {   
            var validationResult=await _updateCourseValidator.ValidateAsync(updateCourseDto);
            if (!validationResult.IsValid)
            {
                return BadRequest(validationResult.Errors);
            }
            await _courseService.UpdateCourseAsync(id, updateCourseDto);
            return NoContent();
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteCourse(int id)
        {
            await _courseService.DeleteCourseAsync(id);
            return NoContent();
        }

        [HttpPatch("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> UpdateDescription(int id, [FromBody] CourseUpdateDescriptionDto model)
        {
             await _courseService.UpdateDescriptionAsync(id,model.Description);
            return NoContent();
        }
    }
}
