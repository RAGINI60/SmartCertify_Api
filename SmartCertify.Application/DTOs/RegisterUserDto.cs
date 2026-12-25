using System.ComponentModel.DataAnnotations;

namespace SmartCertify.Application.DTOs;

/// Body of POST api/User/register. Same rules as the Angular register form.
public class RegisterUserDto
{
    [Required, MinLength(3), MaxLength(50)]
    [RegularExpression(@"^[A-Za-z][A-Za-z .'-]*$",
        ErrorMessage = "Full name can contain only letters, spaces, dots, apostrophes and hyphens.")]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [RegularExpression(@"^[0-9]{10}$", ErrorMessage = "Phone number must be exactly 10 digits.")]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, EmailAddress, MaxLength(100)]
    public string Username { get; set; } = string.Empty;      // the user's email

    [Required, MinLength(8)]
    [RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z\d]).{8,}$",
        ErrorMessage = "Password must include uppercase, lowercase, a number and a special character.")]
    public string Password { get; set; } = string.Empty;
}
