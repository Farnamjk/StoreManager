using StoreManager.Application.DTOs;
using StoreManager.Application.Services;
using StoreManager.Domain.Entities;

namespace StoreManager.Tests.Unit;

public class CouponServiceTests
{
    private static CouponService CreateService(TestDbContext db) => new(db.Context);

    [Fact]
    public async Task ValidateAsync_PercentCoupon_ReturnsPercentageOfSubtotal()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);
        await service.CreateAsync(new CreateCouponDto("SAVE10", CouponDiscountType.Percent, 10));

        var result = await service.ValidateAsync("save10", 200m); // code is case-insensitive

        Assert.True(result.Valid);
        Assert.Equal(20m, result.DiscountAmount);
    }

    [Fact]
    public async Task ValidateAsync_FixedCoupon_CapsAtSubtotal()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);
        await service.CreateAsync(new CreateCouponDto("FLAT50", CouponDiscountType.FixedAmount, 50));

        var result = await service.ValidateAsync("FLAT50", 30m);

        Assert.True(result.Valid);
        Assert.Equal(30m, result.DiscountAmount); // never more than the subtotal
    }

    [Fact]
    public async Task ValidateAsync_ExpiredCoupon_IsInvalid()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);
        await service.CreateAsync(new CreateCouponDto("OLD", CouponDiscountType.Percent, 10,
            ExpiresAt: DateTime.UtcNow.AddDays(-1)));

        var result = await service.ValidateAsync("OLD", 100m);

        Assert.False(result.Valid);
        Assert.Contains("expired", result.Message);
    }

    [Fact]
    public async Task ValidateAsync_BelowMinTotal_IsInvalid()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);
        await service.CreateAsync(new CreateCouponDto("BIG", CouponDiscountType.Percent, 10, MinOrderTotal: 500));

        var result = await service.ValidateAsync("BIG", 100m);

        Assert.False(result.Valid);
        Assert.Contains("minimum", result.Message);
    }

    [Fact]
    public async Task ValidateAsync_UsageLimitReached_IsInvalid()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);
        await service.CreateAsync(new CreateCouponDto("ONCE", CouponDiscountType.Percent, 10, UsageLimit: 1));

        var (coupon, _) = await service.ApplyAsync("ONCE", 100m);
        coupon.TimesUsed++;
        await db.Context.SaveChangesAsync();

        var result = await service.ValidateAsync("ONCE", 100m);

        Assert.False(result.Valid);
        Assert.Contains("usage limit", result.Message);
    }

    [Fact]
    public async Task ValidateAsync_UnknownCode_IsInvalid()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);

        var result = await service.ValidateAsync("NOPE", 100m);

        Assert.False(result.Valid);
        Assert.Contains("does not exist", result.Message);
    }

    [Fact]
    public async Task CreateAsync_DuplicateCode_Throws()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);
        await service.CreateAsync(new CreateCouponDto("DUP", CouponDiscountType.Percent, 5));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(new CreateCouponDto("dup", CouponDiscountType.Percent, 5)));
    }

    [Fact]
    public async Task CreateAsync_PercentOver100_Throws()
    {
        using var db = new TestDbContext();
        var service = CreateService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(new CreateCouponDto("BAD", CouponDiscountType.Percent, 150)));
    }
}
