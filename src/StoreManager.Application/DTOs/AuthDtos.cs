using System.ComponentModel.DataAnnotations;

namespace StoreManager.Application.DTOs;

public record RegisterDto(
    [Required, EmailAddress, StringLength(150)] string Email,
    [Required, StringLength(100, MinimumLength = 6)] string Password);

public record LoginDto(
    [Required, EmailAddress] string Email,
    [Required] string Password);

/// <summary>Returned by login/register/refresh. Access token is short-lived (15 min); use the refresh token to renew it.</summary>
public record AuthResponseDto(
    string Token,
    string Email,
    string Role,
    DateTime ExpiresAt,
    string? RefreshToken = null,
    DateTime? RefreshTokenExpiresAt = null);

public record RefreshTokenRequestDto(
    [Required] string RefreshToken);

public record RevokeTokenRequestDto(
    [Required] string RefreshToken);

/// <summary>Request a verification email for the currently signed-in user.</summary>
public record RequestVerificationDto(
    [Required, EmailAddress] string Email);

public record VerifyEmailDto(
    [Required] string Token);

public record ForgotPasswordDto(
    [Required, EmailAddress] string Email);

public record ResetPasswordDto(
    [Required] string Token,
    [Required, StringLength(100, MinimumLength = 6)] string NewPassword);

/// <summary>
/// Result of an email-flow request. In demo mode (no SMTP configured) the
/// raw token is returned as <c>DemoToken</c> so the flow can be completed
/// from Swagger; with a real SMTP server it is null and the token only
/// travels by email. Never expose this in production with real users.
/// </summary>
public record EmailFlowResponseDto(
    string Message,
    string? DemoToken = null);
