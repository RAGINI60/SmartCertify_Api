using System;
using SmartCertify.Application.DTOs;
using SmartCertify.Domain.Models;

namespace SmartCertify.Application.Interfaces;

public interface IAuthService
{
  public  Task<TokenResponseDto?> LoginAsync(UserDto request);
    

  public  Task<UserResponseDto?> RegisterAsync(RegisterUserDto request);
  
  public Task<TokenResponseDto?> RefreshTokenAsync(RefreshTokenRequestDto request);

  public Task RevokeRefreshTokenAsync(Guid userId);

}
