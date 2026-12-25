using System;
using FluentValidation;
using SmartCertify.Application.DTOs;

namespace SmartCertify.Application.DTOValidations;

public class CreateCourseValidator:AbstractValidator<CreateCourseDto>
{   
    private readonly ICourseRepository courseRepository;
    public CreateCourseValidator(ICourseRepository courseRepository)
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Course name is required.")
            .MaximumLength(100)
            .MustAsync(async(title,cancellation)=>
            !await courseRepository.IsTitleDuplicateAsync(title))
            .WithMessage("Course name must be unique.");

        RuleFor(x => x.Description)
            .NotEmpty().WithMessage("Course description is required.")
            .MaximumLength(500).WithMessage("Course description cannot exceed 500 characters.");

          this.courseRepository = courseRepository;  
    }
}
