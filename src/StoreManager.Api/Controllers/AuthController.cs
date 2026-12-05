using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StoreManager.Application.DTOs;
using StoreManager.Application.Services;

namespace StoreManager.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Route("api/[controller]")]
public class AuthController(IAuthService service) : ControllerBase
{
    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponseDto>> Register(RegisterDto dto, CancellationToken ct)
    {
        var result = await service.RegisterAsync(dto, ct);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponseDto>> Login(LoginDto dto, CancellationToken ct)
        => Ok(await service.LoginAsync(dto, ct));

    /// <summary>
    /// Rotates the refresh token: the old one is revoked and a new
    /// access + refresh token pair is returned.
    /// </summary>
    [HttpPost("refresh")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponseDto>> Refresh(RefreshTokenRequestDto dto, CancellationToken ct)
        => Ok(await service.RefreshAsync(dto.RefreshToken, ct));

    [HttpPost("revoke")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Revoke(RevokeTokenRequestDto dto, CancellationToken ct)
    {
        await service.RevokeAsync(dto.RefreshToken, ct);
        return NoContent();
    }

    // --- Email verification & password reset -------------------------------
    // No SMTP server is configured by default: the token is logged by the
    // email sender AND returned as DemoToken so the flow works from Swagger.
    // With a real SMTP server configured the token only travels by email.

    /// <summary>Sends a verification email to the signed-in user's address.</summary>
    [HttpPost("request-verification")]
    [Authorize]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<EmailFlowResponseDto>> RequestVerification(
        CancellationToken ct)
    {
        // NOTE: the JWT handler maps the "sub" claim to NameIdentifier by
        // default, so look for both names.
        var sub = User.FindFirst(
                System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(sub, out var userId))
            return Unauthorized("Missing user id claim.");
        return Ok(await service.RequestEmailVerificationAsync(userId, ct));
    }

    [HttpPost("verify-email")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<EmailFlowResponseDto>> VerifyEmail(VerifyEmailDto dto, CancellationToken ct)
        => Ok(await service.VerifyEmailAsync(dto.Token, ct));

    [HttpPost("forgot-password")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<EmailFlowResponseDto>> ForgotPassword(ForgotPasswordDto dto, CancellationToken ct)
        => Ok(await service.ForgotPasswordAsync(dto.Email, ct));

    [HttpPost("reset-password")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<EmailFlowResponseDto>> ResetPassword(ResetPasswordDto dto, CancellationToken ct)
        => Ok(await service.ResetPasswordAsync(dto.Token, dto.NewPassword, ct));
}
