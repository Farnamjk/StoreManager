using Microsoft.EntityFrameworkCore;
using StoreManager.Application.Common;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Domain.Entities;

namespace StoreManager.Application.Services;

public interface ICouponService
{
    Task<PagedResult<CouponReadDto>> ListAsync(PagedQuery query, CancellationToken ct = default);
    Task<CouponReadDto> GetByIdAsync(int id, CancellationToken ct = default);
    Task<CouponReadDto> CreateAsync(CreateCouponDto dto, CancellationToken ct = default);
    Task<CouponReadDto> UpdateAsync(int id, UpdateCouponDto dto, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);

    /// <summary>Checks a coupon against an order subtotal. Returns the discount (0 when invalid — with a reason).</summary>
    Task<CouponValidationDto> ValidateAsync(string code, decimal subtotal, CancellationToken ct = default);

    /// <summary>Loads a usable coupon and computes its discount. Throws when the coupon cannot be used.</summary>
    Task<(Coupon Coupon, decimal Discount)> ApplyAsync(string code, decimal subtotal, CancellationToken ct = default);
}

public class CouponService(IAppDbContext db) : ICouponService
{
    public async Task<PagedResult<CouponReadDto>> ListAsync(PagedQuery query, CancellationToken ct = default)
    {
        var q = db.Coupons.AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = $"%{query.Search.Trim().ToUpperInvariant()}%";
            q = q.Where(c => EF.Functions.Like(c.Code.ToUpper(), s));
        }

        q = query.SortDir.ToLowerInvariant() == "desc"
            ? q.OrderByDescending(c => c.CreatedAt)
            : q.OrderBy(c => c.CreatedAt);

        var total = await q.CountAsync(ct);
        var items = await q
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(c => ToDto(c))
            .ToListAsync(ct);

        return new PagedResult<CouponReadDto>
        {
            Items = items, TotalCount = total, Page = query.Page, PageSize = query.PageSize
        };
    }

    public async Task<CouponReadDto> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var coupon = await db.Coupons.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Coupon {id} was not found.");
        return ToDto(coupon);
    }

    public async Task<CouponReadDto> CreateAsync(CreateCouponDto dto, CancellationToken ct = default)
    {
        var code = dto.Code.Trim().ToUpperInvariant();
        if (await db.Coupons.AnyAsync(c => c.Code == code, ct))
            throw new InvalidOperationException($"A coupon with code '{code}' already exists.");

        if (dto.DiscountType == CouponDiscountType.Percent && dto.DiscountValue is < 0 or > 100)
            throw new InvalidOperationException("A percent discount must be between 0 and 100.");

        var coupon = new Coupon
        {
            Code = code,
            DiscountType = dto.DiscountType,
            DiscountValue = dto.DiscountValue,
            MinOrderTotal = dto.MinOrderTotal,
            ExpiresAt = dto.ExpiresAt,
            UsageLimit = dto.UsageLimit,
            IsActive = dto.IsActive
        };

        db.Coupons.Add(coupon);
        await db.SaveChangesAsync(ct);
        return ToDto(coupon);
    }

    public async Task<CouponReadDto> UpdateAsync(int id, UpdateCouponDto dto, CancellationToken ct = default)
    {
        var coupon = await db.Coupons.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Coupon {id} was not found.");

        if (dto.DiscountType == CouponDiscountType.Percent && dto.DiscountValue is < 0 or > 100)
            throw new InvalidOperationException("A percent discount must be between 0 and 100.");

        coupon.DiscountType = dto.DiscountType;
        coupon.DiscountValue = dto.DiscountValue;
        coupon.MinOrderTotal = dto.MinOrderTotal;
        coupon.ExpiresAt = dto.ExpiresAt;
        coupon.UsageLimit = dto.UsageLimit;
        coupon.IsActive = dto.IsActive;

        await db.SaveChangesAsync(ct);
        return ToDto(coupon);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var coupon = await db.Coupons.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Coupon {id} was not found.");
        db.Coupons.Remove(coupon);
        await db.SaveChangesAsync(ct);
    }

    public async Task<CouponValidationDto> ValidateAsync(string code, decimal subtotal, CancellationToken ct = default)
    {
        var normalized = code.Trim().ToUpperInvariant();
        var coupon = await db.Coupons.FirstOrDefaultAsync(c => c.Code == normalized, ct);
        if (coupon is null)
            return new CouponValidationDto(false, normalized, 0, $"Coupon '{normalized}' does not exist.");

        if (!coupon.IsActive)
            return new CouponValidationDto(false, normalized, 0, $"Coupon '{normalized}' is inactive.");
        if (coupon.IsExpired)
            return new CouponValidationDto(false, normalized, 0, $"Coupon '{normalized}' has expired.");
        if (coupon.IsExhausted)
            return new CouponValidationDto(false, normalized, 0, $"Coupon '{normalized}' has reached its usage limit.");
        if (subtotal < coupon.MinOrderTotal)
            return new CouponValidationDto(false, normalized, 0,
                $"Coupon '{normalized}' requires a minimum order total of {coupon.MinOrderTotal:0.00}.");

        return new CouponValidationDto(true, normalized, ComputeDiscount(coupon, subtotal),
            $"Coupon '{normalized}' is valid.");
    }

    public async Task<(Coupon Coupon, decimal Discount)> ApplyAsync(string code, decimal subtotal, CancellationToken ct = default)
    {
        var result = await ValidateAsync(code, subtotal, ct);
        if (!result.Valid)
            throw new InvalidOperationException(result.Message);

        var coupon = await db.Coupons.FirstAsync(c => c.Code == result.Code, ct);
        return (coupon, result.DiscountAmount);
    }

    private static decimal ComputeDiscount(Coupon coupon, decimal subtotal)
    {
        var discount = coupon.DiscountType == CouponDiscountType.Percent
            ? subtotal * coupon.DiscountValue / 100m
            : coupon.DiscountValue;
        // A fixed discount never exceeds the subtotal.
        return Math.Min(discount, subtotal);
    }

    private static CouponReadDto ToDto(Coupon c) => new(
        c.Id, c.Code, c.DiscountType.ToString(), c.DiscountValue, c.MinOrderTotal,
        c.ExpiresAt, c.UsageLimit, c.TimesUsed, c.IsActive, c.IsUsable, c.CreatedAt);
}
