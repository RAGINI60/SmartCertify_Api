using System.ComponentModel.DataAnnotations;

namespace SmartCertify.Application.DTOs;

/// Body of POST api/User/login.
public class UserDto
{
    [Required, EmailAddress, MaxLength(100)]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;     // plain text over HTTPS; only the hash is stored
}
