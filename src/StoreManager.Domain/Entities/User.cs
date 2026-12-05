namespace StoreManager.Domain.Entities;

public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Customer;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>True once the email address was confirmed via the verification flow.</summary>
    public bool EmailVerified { get; set; }

    /// <summary>SHA-256 hash of the email-verification token (raw token is emailed, never stored).</summary>
    public string? EmailVerificationTokenHash { get; set; }
    public DateTime? EmailVerificationTokenExpiresAt { get; set; }

    /// <summary>SHA-256 hash of the password-reset token (raw token is emailed, never stored).</summary>
    public string? PasswordResetTokenHash { get; set; }
    public DateTime? PasswordResetTokenExpiresAt { get; set; }
}
