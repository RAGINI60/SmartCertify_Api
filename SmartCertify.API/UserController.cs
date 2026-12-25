using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SmartCertify.Application.DTOs;
using SmartCertify.Application.Interfaces;
using SmartCertify.Domain.Models;
using SmartCertify.Infrastructure;

namespace SmartCertify.API
{
    [Route("api/[controller]")]
    [ApiController]
    public class UserController(IAuthService authService, IConfiguration configuration,IEmailService emailService,
        SmartCertifyContext context, ILogger<UserController> logger) : ControllerBase
    {
        [HttpPost("register")]
        [EnableRateLimiting("auth")]
        public async Task<ActionResult<UserResponseDto>> Register([FromBody] RegisterUserDto request)
        {
            var user=await authService.RegisterAsync(request);
            if(user is null)
            {
                return BadRequest("User already exists");
            }
            return Ok(user);
        }

        [HttpPost("login")]
        [EnableRateLimiting("auth")]
        public async Task<ActionResult<TokenResponseDto>> Login([FromBody] UserDto request)
        {
           var result =await authService.LoginAsync(request);
            if(result is null)
            {
                return BadRequest("Invalid credentials");
            }
            return Ok(result);
        }

   [HttpPost("refresh-token")]
   [EnableRateLimiting("refresh")]
    public async Task<ActionResult<TokenResponseDto?>> RefreshToken(RefreshTokenRequestDto request)
    {
        var result=await authService.RefreshTokenAsync(request);
        if(result is null || result.AccessToken is null || result.RefreshToken is null)
        {
            return BadRequest("Invalid refresh token");
        }

       return Ok(result);
    }

    /// Ends the session: the refresh token is revoked, so it can't be used to get new access tokens.
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            await authService.RevokeRefreshTokenAsync(userId);
        return NoContent();
    }

    private static string GenerateResetToken() =>
    Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));      // 256-bit random token

    private static string HashToken(string token) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    [HttpPost("forgot-password")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordDto dto)
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Username == dto.Email);

        if (user != null)
        {
            var token = GenerateResetToken();
            user.PasswordResetTokenHash = HashToken(token);
            user.PasswordResetTokenExpiry = DateTime.UtcNow.AddMinutes(30);
            await context.SaveChangesAsync();

            var link = $"{configuration["FrontendUrl"]}/reset-password" +
                       $"?token={Uri.EscapeDataString(token)}&email={Uri.EscapeDataString(dto.Email)}";

            try
            {
                await emailService.SendAsync(dto.Email, "Reset your SmartCertify password",
                    $"<p>Click the link below to reset your password. It expires in 30 minutes.</p>" +
                    $"<p><a href=\"{link}\">Reset password</a></p>" +
                    $"<p>If you didn't request this, you can ignore this email.</p>");
            }
            catch (Exception ex)
            {
                // Don't return an error: a 500 only for registered emails would reveal which emails exist
                logger.LogError(ex, "Could not send the password reset email");
            }
        }

        // Same response whether or not the email exists, so registered emails can't be discovered
        return Ok(new { message = "If that email is registered, a reset link has been sent." });
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword(ResetPasswordDto dto)
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Username == dto.Email);

        if (user == null
            || user.PasswordResetTokenHash == null
            || user.PasswordResetTokenHash != HashToken(dto.Token)
            || user.PasswordResetTokenExpiry < DateTime.UtcNow)
        {
            return BadRequest(new { message = "This reset link is invalid or has expired." });
        }

        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, dto.NewPassword);

        user.PasswordResetTokenHash = null;      // the link only works once
        user.PasswordResetTokenExpiry = null;
        user.RefreshToken = null;             // log out any other sessions

        await context.SaveChangesAsync();
        return Ok(new { message = "Your password has been reset. You can now log in." });
    }

    // ───────────── Profile of the logged-in user ("me") ─────────────
    // The user is always taken from the JWT, never from the request, so nobody can edit someone else's profile.

    private const long MaxPictureBytes = 2 * 1024 * 1024;     // same 2 MB limit as the Angular page
    private const string PictureFolder = "uploads/profile-pictures";

    private async Task<User?> GetCurrentUserAsync()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(id, out var userId) ? await context.Users.FindAsync(userId) : null;
    }

    private static ProfileDto ToProfileDto(User u) => new()
    {
        Username = u.Username,
        FullName = u.FullName,
        PhoneNumber = u.PhoneNumber,
        ProfilePictureUrl = u.ProfilePictureUrl
    };

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<ProfileDto>> GetMyProfile()
    {
        var me = await GetCurrentUserAsync();
        if (me is null) return Unauthorized();
        return Ok(ToProfileDto(me));
    }

    [Authorize]
    [HttpPut("me")]
    public async Task<ActionResult<ProfileDto>> UpdateMyProfile([FromBody] UpdateProfileDto dto)
    {
        var me = await GetCurrentUserAsync();
        if (me is null) return Unauthorized();

        me.FullName = dto.FullName.Trim();
        me.PhoneNumber = dto.PhoneNumber.Trim();
        await context.SaveChangesAsync();

        return Ok(ToProfileDto(me));
    }

    [Authorize]
    [HttpPost("profile-picture")]
    [RequestSizeLimit(MaxPictureBytes + 64 * 1024)]           // a little room for the multipart headers
    public async Task<IActionResult> UploadProfilePicture(IFormFile file, [FromServices] IWebHostEnvironment env)
    {
        var me = await GetCurrentUserAsync();
        if (me is null) return Unauthorized();

        if (file is null || file.Length == 0)
            return BadRequest("Please choose an image.");
        if (file.Length > MaxPictureBytes)
            return BadRequest("Please choose a JPG, PNG or WEBP image under 2 MB.");

        // Check the file's actual bytes, not its name or Content-Type (both can be faked)
        var header = new byte[12];
        await using (var peek = file.OpenReadStream())
            await peek.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);

        var extension = DetectImageExtension(header);
        if (extension is null)
            return BadRequest("Please choose a JPG, PNG or WEBP image under 2 MB.");

        var webRoot = env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot");
        var folder = Path.Combine(webRoot, PictureFolder);
        Directory.CreateDirectory(folder);

        // One file per user, named by their id (never by the uploaded file name)
        foreach (var old in Directory.GetFiles(folder, $"{me.Id}.*"))
            System.IO.File.Delete(old);

        var fileName = $"{me.Id}{extension}";
        await using (var target = System.IO.File.Create(Path.Combine(folder, fileName)))
            await file.CopyToAsync(target);

        // ?v=... changes on every upload, so browsers don't keep showing the old cached picture
        me.ProfilePictureUrl = $"/{PictureFolder}/{fileName}?v={DateTime.UtcNow.Ticks}";
        await context.SaveChangesAsync();

        return Ok(new { profilePictureUrl = me.ProfilePictureUrl });
    }

    private static string? DetectImageExtension(byte[] h)
    {
        if (h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return ".jpg";
        if (h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47) return ".png";
        if (h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F' &&
            h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P') return ".webp";
        return null;
    }

    [Authorize]
    [HttpPut("change-password")]
    [EnableRateLimiting("auth")]                               // 5 tries/minute, slows down guessing the current password
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordDto dto)
    {
        var me = await GetCurrentUserAsync();
        if (me is null) return Unauthorized();

        var hasher = new PasswordHasher<User>();
        if (hasher.VerifyHashedPassword(me, me.PasswordHash, dto.CurrentPassword) == PasswordVerificationResult.Failed)
            return BadRequest("Your current password is incorrect.");

        if (dto.CurrentPassword == dto.NewPassword)
            return BadRequest("The new password must be different from the current one.");

        me.PasswordHash = hasher.HashPassword(me, dto.NewPassword);
        me.PasswordResetTokenHash = null;                      // any pending reset link stops working
        me.PasswordResetTokenExpiry = null;
        me.RefreshToken = null;                                // other devices are logged out when their token expires
        me.ReferenceTokenExpiryTime = null;
        await context.SaveChangesAsync();

        return Ok(new { message = "Your password has been changed. Other devices will be signed out." });
    }

    }
}
