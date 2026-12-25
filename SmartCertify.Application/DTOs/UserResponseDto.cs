using System;

namespace SmartCertify.Application.DTOs;

// Safe view of a user returned by the API; never includes password hashes or tokens.
public class UserResponseDto
{
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
}
