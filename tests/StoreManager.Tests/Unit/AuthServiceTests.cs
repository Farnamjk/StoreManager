using Microsoft.EntityFrameworkCore;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Application.Services;
using StoreManager.Domain.Entities;
using StoreManager.Infrastructure.Security;

namespace StoreManager.Tests.Unit;

public class AuthServiceTests
{
    private sealed class StubJwtTokenService : IJwtTokenService
    {
        public string CreateToken(User user) => "test-access-token";
        public DateTime GetAccessTokenExpiry() => DateTime.UtcNow.AddMinutes(15);
    }

    private static AuthService CreateService(TestDbContext db)
        => new(db.Context, new PasswordHasher(), new StubJwtTokenService());

    [Fact]
    public async Task RegisterAsync_CreatesCustomerUser()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);

        var result = await service.RegisterAsync(new RegisterDto("new@example.com", "Secret123"));

        Assert.Equal("test-access-token", result.Token);
        Assert.Equal("Customer", result.Role);
        Assert.NotNull(result.RefreshToken);
        Assert.NotNull(result.RefreshTokenExpiresAt);
        Assert.Single(await db.Context.Users.ToListAsync());
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_ReturnsToken()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);
        await service.RegisterAsync(new RegisterDto("user@example.com", "Secret123"));

        var result = await service.LoginAsync(new LoginDto("user@example.com", "Secret123"));

        Assert.Equal("test-access-token", result.Token);
        Assert.NotNull(result.RefreshToken);
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ThrowsUnauthorized()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);
        await service.RegisterAsync(new RegisterDto("user@example.com", "Secret123"));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.LoginAsync(new LoginDto("user@example.com", "wrong-password")));
    }

    [Fact]
    public async Task RefreshAsync_RotatesToken_OldTokenRejectedAfterwards()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);
        var login = await service.RegisterAsync(new RegisterDto("user@example.com", "Secret123"));

        var refreshed = await service.RefreshAsync(login.RefreshToken!);

        Assert.NotNull(refreshed.RefreshToken);
        Assert.NotEqual(login.RefreshToken, refreshed.RefreshToken);

        // The old refresh token is revoked by rotation and must not work again.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.RefreshAsync(login.RefreshToken!));
    }

    [Fact]
    public async Task RevokeAsync_ThenRefresh_Fails()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);
        var login = await service.RegisterAsync(new RegisterDto("user@example.com", "Secret123"));

        await service.RevokeAsync(login.RefreshToken!);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.RefreshAsync(login.RefreshToken!));
    }
}
