using System;

namespace SmartCertify.Domain.Models;

public class User
{  
    public Guid Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string? RefreshToken { get; set; }

    public DateTime? ReferenceTokenExpiryTime { get; set; } 
    
    public string FullName { get; set; } = string.Empty;
   public string PhoneNumber { get; set; } = string.Empty;

   public string? PasswordResetTokenHash { get; set; }
   public DateTime? PasswordResetTokenExpiry { get; set; }

   // Relative URL of the uploaded picture (file lives in SmartCertify.API/wwwroot/uploads/profile-pictures)
   public string? ProfilePictureUrl { get; set; }

}
