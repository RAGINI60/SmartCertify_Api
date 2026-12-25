using System;
using FluentValidation;
using SmartCertify.Application.DTOs;

namespace SmartCertify.Application.DTOValidations;

public class UpdateCourseValidator:AbstractValidator<UpdateCourseDto>
{
   public UpdateCourseValidator(ICourseRepository courseRepository)
   {
      
   
   RuleFor(x=>x.Title).NotNull()
   .NotEmpty()
   .MustAsync(async(title,cancellation)=>
   title==null || !await courseRepository.IsTitleDuplicateAsync(title))
   .WithMessage("Course name must be unique.");

    RuleFor(x=>x.Description).NotNull()
    .NotEmpty()
    .MaximumLength(500).WithMessage("Course description cannot exceed 500 characters.");
}
}
