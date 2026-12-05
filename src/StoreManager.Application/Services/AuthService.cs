using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Domain.Entities;

namespace StoreManager.Application.Services;

public interface IAuthService
{
    Task<AuthResponseDto> RegisterAsync(RegisterDto dto, CancellationToken ct = default);
    Task<AuthResponseDto> LoginAsync(LoginDto dto, CancellationToken ct = default);
    Task<AuthResponseDto> RefreshAsync(string refreshToken, CancellationToken ct = default);
    Task RevokeAsync(string refreshToken, CancellationToken ct = default);

    /// <summary>Sends a verification email to the user (demo mode returns the token in the response).</summary>
    Task<EmailFlowResponseDto> RequestEmailVerificationAsync(int userId, CancellationToken ct = default);
    Task<EmailFlowResponseDto> VerifyEmailAsync(string token, CancellationToken ct = default);
    Task<EmailFlowResponseDto> ForgotPasswordAsync(string email, CancellationToken ct = default);
    Task<EmailFlowResponseDto> ResetPasswordAsync(string token, string newPassword, CancellationToken ct = default);
}

public class AuthService(
    IAppDbContext db,
    IPasswordHasher hasher,
    IJwtTokenService tokens,
    IEmailSender? email = null) : IAuthService
{
    // Refresh tokens live 7 days; access tokens are short-lived (see Jwt:ExpiryMinutes).
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);

    public async Task<AuthResponseDto> RegisterAsync(RegisterDto dto, CancellationToken ct = default)
    {
        if (await db.Users.AnyAsync(u => u.Email == dto.Email, ct))
            throw new InvalidOperationException($"An account with email '{dto.Email}' already exists.");

        var user = new User
        {
            Email = dto.Email,
            PasswordHash = hasher.Hash(dto.Password),
            Role = UserRole.Customer
        };

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        return await BuildResponseAsync(user, ct);
    }

    public async Task<AuthResponseDto> LoginAsync(LoginDto dto, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == dto.Email, ct);

        if (user is null || !hasher.Verify(dto.Password, user.PasswordHash))
            throw new UnauthorizedAccessException("Invalid email or password.");

        return await BuildResponseAsync(user, ct);
    }

    /// <summary>
    /// Rotates a refresh token: the presented token is revoked and a new
    /// access + refresh token pair is returned. A revoked/expired token
    /// cannot be reused.
    /// </summary>
    public async Task<AuthResponseDto> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var stored = await FindActiveTokenAsync(refreshToken, ct)
            ?? throw new UnauthorizedAccessException("Invalid or expired refresh token.");

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == stored.UserId, ct)
            ?? throw new UnauthorizedAccessException("Invalid or expired refresh token.");

        var (raw, replacement) = CreateRefreshToken(user.Id);
        stored.RevokedAt = DateTime.UtcNow;
        stored.ReplacedByTokenHash = replacement.TokenHash;
        db.RefreshTokens.Add(replacement);
        await db.SaveChangesAsync(ct);

        return new AuthResponseDto(
            tokens.CreateToken(user),
            user.Email,
            user.Role.ToString(),
            tokens.GetAccessTokenExpiry(),
            raw,
            replacement.ExpiresAt);
    }

    public async Task RevokeAsync(string refreshToken, CancellationToken ct = default)
    {
        var stored = await FindActiveTokenAsync(refreshToken, ct);
        if (stored is null)
            return; // revoking an unknown token is a no-op (do not leak info)

        stored.RevokedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    // --- Email verification & password reset -------------------------------
    // Only the SHA-256 hash of a token is stored; the raw token travels by
    // email (and, in demo/log-only mode, is returned in the response so the
    // flow can be completed from Swagger without a mail server).

    public async Task<EmailFlowResponseDto> RequestEmailVerificationAsync(int userId, CancellationToken ct = default)
    {
        RequireEmailSender();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new KeyNotFoundException($"User {userId} was not found.");

        if (user.EmailVerified)
            return new EmailFlowResponseDto("Email is already verified.");

        var (raw, hash) = CreateEmailToken();
        user.EmailVerificationTokenHash = hash;
        user.EmailVerificationTokenExpiresAt = DateTime.UtcNow.AddHours(24);
        await db.SaveChangesAsync(ct);

        await email!.SendAsync(user.Email, "Verify your StoreManager email",
            $"Hi,\n\nPlease verify your StoreManager email address with this token:\n\n{raw}\n\n" +
            "It expires in 24 hours. Paste it into POST /api/auth/verify-email.\n",
            ct);

        return new EmailFlowResponseDto(
            "Verification email sent.",
            DemoToken(raw));
    }

    public async Task<EmailFlowResponseDto> VerifyEmailAsync(string token, CancellationToken ct = default)
    {
        var hash = HashToken(token);
        var user = await db.Users.FirstOrDefaultAsync(
            u => u.EmailVerificationTokenHash == hash, ct);

        if (user is null || user.EmailVerificationTokenExpiresAt is null
            || DateTime.UtcNow >= user.EmailVerificationTokenExpiresAt.Value)
            throw new UnauthorizedAccessException("Invalid or expired verification token.");

        user.EmailVerified = true;
        user.EmailVerificationTokenHash = null;
        user.EmailVerificationTokenExpiresAt = null;
        await db.SaveChangesAsync(ct);

        return new EmailFlowResponseDto($"Email {user.Email} verified.");
    }

    public async Task<EmailFlowResponseDto> ForgotPasswordAsync(string emailAddress, CancellationToken ct = default)
    {
        RequireEmailSender();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == emailAddress, ct);

        // Always respond the same way: never reveal whether the email exists.
        if (user is null)
            return new EmailFlowResponseDto(
                "If an account exists for this email, a reset link was sent.");

        var (raw, hash) = CreateEmailToken();
        user.PasswordResetTokenHash = hash;
        user.PasswordResetTokenExpiresAt = DateTime.UtcNow.AddHours(1);
        await db.SaveChangesAsync(ct);

        await email!.SendAsync(user.Email, "Reset your StoreManager password",
            $"Hi,\n\nUse this token to reset your StoreManager password:\n\n{raw}\n\n" +
            "It expires in 1 hour. Paste it into POST /api/auth/reset-password " +
            "together with your new password.\n",
            ct);

        return new EmailFlowResponseDto(
            "If an account exists for this email, a reset link was sent.",
            DemoToken(raw));
    }

    public async Task<EmailFlowResponseDto> ResetPasswordAsync(string token, string newPassword, CancellationToken ct = default)
    {
        var hash = HashToken(token);
        var user = await db.Users.FirstOrDefaultAsync(
            u => u.PasswordResetTokenHash == hash, ct);

        if (user is null || user.PasswordResetTokenExpiresAt is null
            || DateTime.UtcNow >= user.PasswordResetTokenExpiresAt.Value)
            throw new UnauthorizedAccessException("Invalid or expired reset token.");

        user.PasswordHash = hasher.Hash(newPassword);
        user.PasswordResetTokenHash = null;
        user.PasswordResetTokenExpiresAt = null;

        // A password reset invalidates all existing refresh tokens.
        var activeTokens = await db.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var t in activeTokens)
            t.RevokedAt = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return new EmailFlowResponseDto("Password reset. You can now log in with the new password.");
    }

    private void RequireEmailSender()
    {
        if (email is null)
            throw new InvalidOperationException("Email sending is not configured.");
    }

    /// <summary>Raw token only in demo (log-only) mode; null once a real SMTP server is configured.</summary>
    private string? DemoToken(string raw) => email is { IsLogOnly: true } ? raw : null;

    private static (string Raw, string Hash) CreateEmailToken()
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        return (raw, HashToken(raw));
    }

    private async Task<AuthResponseDto> BuildResponseAsync(User user, CancellationToken ct)
    {
        var (raw, entity) = CreateRefreshToken(user.Id);
        db.RefreshTokens.Add(entity);
        await db.SaveChangesAsync(ct);

        return new AuthResponseDto(
            tokens.CreateToken(user),
            user.Email,
            user.Role.ToString(),
            tokens.GetAccessTokenExpiry(),
            raw,
            entity.ExpiresAt);
    }

    private async Task<RefreshToken?> FindActiveTokenAsync(string rawToken, CancellationToken ct)
    {
        var hash = HashToken(rawToken);
        var stored = await db.RefreshTokens
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        return stored is { IsActive: true } ? stored : null;
    }

    private (string Raw, RefreshToken Entity) CreateRefreshToken(int userId)
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        var entity = new RefreshToken
        {
            UserId = userId,
            TokenHash = HashToken(raw),
            ExpiresAt = DateTime.UtcNow.Add(RefreshTokenLifetime)
        };
        return (raw, entity);
    }

    private static string HashToken(string rawToken)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
}
