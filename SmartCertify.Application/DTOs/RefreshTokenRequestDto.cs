using System;

namespace SmartCertify.Application.DTOs;

public class RefreshTokenRequestDto
{
  public Guid UserId { get; set; }
  public required string RefreshToken { get; set; } 
}
