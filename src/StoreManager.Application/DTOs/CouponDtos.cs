using System.ComponentModel.DataAnnotations;
using StoreManager.Domain.Entities;

namespace StoreManager.Application.DTOs;

public record CouponReadDto(
    int Id,
    string Code,
    string DiscountType,
    decimal DiscountValue,
    decimal MinOrderTotal,
    DateTime? ExpiresAt,
    int? UsageLimit,
    int TimesUsed,
    bool IsActive,
    bool IsUsable,
    DateTime CreatedAt);

public record CreateCouponDto(
    [Required, StringLength(40)] string Code,
    [Required] CouponDiscountType DiscountType,
    [Range(0.01, 1_000_000)] decimal DiscountValue,
    [Range(0, 1_000_000)] decimal MinOrderTotal = 0,
    DateTime? ExpiresAt = null,
    [Range(1, int.MaxValue)] int? UsageLimit = null,
    bool IsActive = true);

public record UpdateCouponDto(
    [Required] CouponDiscountType DiscountType,
    [Range(0.01, 1_000_000)] decimal DiscountValue,
    [Range(0, 1_000_000)] decimal MinOrderTotal,
    DateTime? ExpiresAt,
    [Range(1, int.MaxValue)] int? UsageLimit,
    bool IsActive);

public record ValidateCouponRequestDto(
    [Required] string Code,
    [Range(0.01, 1_000_000)] decimal Subtotal);

public record CouponValidationDto(
    bool Valid,
    string Code,
    decimal DiscountAmount,
    string Message);
