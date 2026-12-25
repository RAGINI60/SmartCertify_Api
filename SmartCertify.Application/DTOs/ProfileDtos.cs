using System.ComponentModel.DataAnnotations;

namespace SmartCertify.Application.DTOs;

/// What GET/PUT /api/User/me return. Matches the Angular "Profile" model.
public class ProfileDto
{
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string? ProfilePictureUrl { get; set; }        // relative, e.g. "/uploads/profile-pictures/<id>.jpg?v=..."
}

/// Body of PUT /api/User/me. Username (email) is not editable.
public class UpdateProfileDto
{
    [Required, MaxLength(100)]
    [RegularExpression(@"^[a-zA-Z ]+$", ErrorMessage = "Full name can only contain letters and spaces.")]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [RegularExpression(@"^[0-9]{10}$", ErrorMessage = "Phone number must be exactly 10 digits.")]
    public string PhoneNumber { get; set; } = string.Empty;
}

/// Body of PUT /api/User/change-password.
public class ChangePasswordDto
{
    [Required]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, MinLength(8)]
    [RegularExpression(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^A-Za-z\d]).{8,}$",
        ErrorMessage = "Password must include uppercase, lowercase, a number and a special character.")]
    public string NewPassword { get; set; } = string.Empty;
}
