using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;
using SmartCertify.Domain.Models;
using Microsoft.AspNetCore.Identity;
using SmartCertify.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;

namespace SmartCertify.Application.Services;

public class AuthService(SmartCertifyContext context, IConfiguration configuration) : IAuthService
{
    public async Task<TokenResponseDto?> LoginAsync(UserDto request)
    {    
        var user=await context.Users.FirstOrDefaultAsync(u=>u.Username==request.Username);
            if(user is null)
            {
                return null; // User not found
            }

            if(new PasswordHasher<User>().VerifyHashedPassword(user,user.PasswordHash,request.Password)
            == PasswordVerificationResult.Failed){
                return null;
            }
              
            return await CreateTokenResponse(user);

    }

    public async Task<UserResponseDto?> RegisterAsync(RegisterUserDto request)
    {
        if(await context.Users.AnyAsync(u => u.Username == request.Username))
        {
            return null; // User already exists
        }

            var user=new User();
            var hashedpassword=new PasswordHasher<User>()
            .HashPassword(user,request.Password);

             user.FullName=request.FullName.Trim();
             user.PhoneNumber=request.PhoneNumber.Trim();
             user.PasswordHash=hashedpassword;
             user.Username=request.Username.Trim();
             user.Role="User"; // Admins are promoted manually, never via self-registration


             context.Users.Add(user);
             await context.SaveChangesAsync();

            return new UserResponseDto
            {
                Id = user.Id,
                Username = user.Username,
                FullName = user.FullName,
                Role = user.Role
            };
    }

    private async Task<TokenResponseDto> CreateTokenResponse(User? user)
    {
        return new TokenResponseDto
        {
            AccessToken = CreateToken(user),
            RefreshToken = await GenerateAndSaveRefreshTokenAsync(user)
        };
    }

      private string CreateToken(User user)
        {
            var claims=new List<Claim>
            {
                new Claim(ClaimTypes.Name,user.Username),
                new Claim(ClaimTypes.NameIdentifier,user.Id.ToString()),
                new Claim(ClaimTypes.Role,user.Role)
            };

            var key=new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(
                configuration.GetSection("AppSettings:Token").Value!));

            var creds=new SigningCredentials(key,SecurityAlgorithms.HmacSha512);

            var tokenDescriptor=new JwtSecurityToken(
                issuer:configuration.GetValue<string>("AppSettings:Issuer"),
                audience:configuration.GetValue<string>("AppSettings:Audience"),
                claims:claims,
                // Short-lived: the Angular interceptor renews it with the refresh token when it expires
                expires:DateTime.UtcNow.AddMinutes(configuration.GetValue("AppSettings:AccessTokenMinutes", 15)),
                signingCredentials:creds
            );
            return new JwtSecurityTokenHandler().WriteToken(tokenDescriptor);
        }

        private string CreateRefreshToken()
        {
            var randomNumber = new byte[32];
            using var rng = RandomNumberGenerator.Create();
            
                rng.GetBytes(randomNumber);
                return Convert.ToBase64String(randomNumber);
            
        }

        private async Task<string> GenerateAndSaveRefreshTokenAsync(User user)
        {  
            var refreshToken = CreateRefreshToken();
            user.RefreshToken = refreshToken;
            user.ReferenceTokenExpiryTime = DateTime.UtcNow.AddDays(7);
            await context.SaveChangesAsync();
            return refreshToken;
        }

        private async Task<User?> ValidateRefreshTokenAsync(Guid userId, string refreshToken)
        {
            var user = await context.Users.FindAsync(userId);
            if (user == null)
            {
                return null; // User not found  
            }

            if (user.RefreshToken is null || user.RefreshToken != refreshToken || user.ReferenceTokenExpiryTime < DateTime.UtcNow)
            {
                return null; // Invalid or expired refresh token
            }
            return user;
        }

    public async  Task<TokenResponseDto?> RefreshTokenAsync(RefreshTokenRequestDto request)
    {
        var user = await ValidateRefreshTokenAsync(request.UserId, request.RefreshToken);
        if (user == null)
        {
            return null; 
        }

        return await CreateTokenResponse(user);
    }

    /// Logout: the refresh token stops working, so the session can't be renewed.
    public async Task RevokeRefreshTokenAsync(Guid userId)
    {
        var user = await context.Users.FindAsync(userId);
        if (user is null) return;
        user.RefreshToken = null;
        user.ReferenceTokenExpiryTime = null;
        await context.SaveChangesAsync();
    }
}
