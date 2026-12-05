using Microsoft.EntityFrameworkCore;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Application.Services;
using StoreManager.Domain.Entities;
using StoreManager.Infrastructure.Security;

namespace StoreManager.Tests.Unit;

/// <summary>Tests the email verification + password reset flows (AuthService, log-only email sender).</summary>
public class AuthEmailFlowTests
{
    private sealed class StubJwtTokenService : IJwtTokenService
    {
        public string CreateToken(User user) => "test-access-token";
        public DateTime GetAccessTokenExpiry() => DateTime.UtcNow.AddMinutes(15);
    }

    private sealed class StubEmailSender : IEmailSender
    {
        public List<(string To, string Subject, string Body)> Sent { get; } = new();
        public bool IsLogOnly => true;
        public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
        {
            Sent.Add((to, subject, body));
            return Task.CompletedTask;
        }
    }

    private static (AuthService Service, StubEmailSender Mail) CreateService(TestDbContext db)
    {
        var mail = new StubEmailSender();
        var service = new AuthService(db.Context, new PasswordHasher(), new StubJwtTokenService(), mail);
        return (service, mail);
    }

    [Fact]
    public async Task RequestVerification_ThenVerify_MarksEmailVerified()
    {
        using var db = new TestDbContext();
        var (service, mail) = CreateService(db);
        await service.RegisterAsync(new RegisterDto("verify@example.com", "Secret123"));
        var user = await db.Context.Users.SingleAsync(u => u.Email == "verify@example.com");

        var requested = await service.RequestEmailVerificationAsync(user.Id);

        Assert.NotNull(requested.DemoToken); // log-only mode returns the token
        Assert.Single(mail.Sent);
        Assert.Contains(requested.DemoToken!, mail.Sent[0].Body);

        var verified = await service.VerifyEmailAsync(requested.DemoToken!);

        Assert.Contains("verified", verified.Message);
        var after = await db.Context.Users.FindAsync(user.Id);
        Assert.True(after!.EmailVerified);
    }

    [Fact]
    public async Task VerifyEmail_WrongToken_ThrowsUnauthorized()
    {
        using var db = new TestDbContext();
        var (service, _) = CreateService(db);
        await service.RegisterAsync(new RegisterDto("verify2@example.com", "Secret123"));
        var user = await db.Context.Users.SingleAsync(u => u.Email == "verify2@example.com");
        await service.RequestEmailVerificationAsync(user.Id);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.VerifyEmailAsync("not-a-real-token"));
    }

    [Fact]
    public async Task ForgotPassword_ThenReset_AllowsLoginWithNewPassword()
    {
        using var db = new TestDbContext();
        var (service, mail) = CreateService(db);
        await service.RegisterAsync(new RegisterDto("reset@example.com", "OldSecret123"));

        var forgot = await service.ForgotPasswordAsync("reset@example.com");

        Assert.NotNull(forgot.DemoToken);
        Assert.Single(mail.Sent);

        var reset = await service.ResetPasswordAsync(forgot.DemoToken!, "NewSecret456");
        Assert.Contains("reset", reset.Message);

        // Old password no longer works; new one does.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.LoginAsync(new LoginDto("reset@example.com", "OldSecret123")));
        var login = await service.LoginAsync(new LoginDto("reset@example.com", "NewSecret456"));
        Assert.Equal("test-access-token", login.Token);

        // The reset token is single-use.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.ResetPasswordAsync(forgot.DemoToken!, "Another123"));
    }

    [Fact]
    public async Task ForgotPassword_UnknownEmail_ReturnsGenericMessage()
    {
        using var db = new TestDbContext();
        var (service, mail) = CreateService(db);

        var result = await service.ForgotPasswordAsync("nobody@example.com");

        Assert.Null(result.DemoToken);
        Assert.Empty(mail.Sent); // no email sent, no info leaked
    }
}
