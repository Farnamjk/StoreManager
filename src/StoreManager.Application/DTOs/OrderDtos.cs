using System.ComponentModel.DataAnnotations;
using StoreManager.Domain.Entities;

namespace StoreManager.Application.DTOs;

public record OrderItemReadDto(
    int Id,
    int ProductId,
    string? ProductName,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public record OrderReadDto(
    int Id,
    int CustomerId,
    string? CustomerName,
    DateTime OrderDate,
    string Status,
    decimal TotalAmount,
    IReadOnlyList<OrderItemReadDto> Items,
    byte[]? RowVersion,
    decimal DiscountAmount = 0,
    string? CouponCode = null,
    string PaymentStatus = "Unpaid");

public record CreateOrderItemDto(
    [Range(1, int.MaxValue)] int ProductId,
    [Range(1, 10_000)] int Quantity);

public record CreateOrderDto(
    [Range(1, int.MaxValue)] int CustomerId,
    [Required, MinLength(1)] IReadOnlyList<CreateOrderItemDto> Items,
    string? CouponCode = null);

/// <summary>Only the order status can be changed after creation.</summary>
public record UpdateOrderDto(
    [Required] OrderStatus Status,
    byte[]? RowVersion = null);
