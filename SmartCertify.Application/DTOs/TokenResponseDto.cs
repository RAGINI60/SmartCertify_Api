using System;

namespace SmartCertify.Application.DTOs;

public class TokenResponseDto
{
   public required string AccessToken { get; set; } = string.Empty;
   public required string RefreshToken { get; set; } = string.Empty;
}
