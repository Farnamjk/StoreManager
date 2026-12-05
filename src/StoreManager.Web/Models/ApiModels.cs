namespace StoreManager.Web.Models;

public sealed record ProductDto(
    int Id,
    string Name,
    string Description,
    string Sku,
    decimal Price,
    int StockQuantity,
    int CategoryId,
    string? CategoryName,
    DateTime CreatedAt,
    string? ImageUrl);

public sealed record PagedProducts(
    List<ProductDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

public sealed record LoginRequest(string Email, string Password);

public sealed record AuthResponse(
    string Token,
    string? RefreshToken,
    string Email,
    string Role,
    DateTime ExpiresAt,
    DateTime? RefreshTokenExpiresAt);

public sealed record RefreshRequest(string RefreshToken);

public sealed record CreateOrderItem(int ProductId, int Quantity);

public sealed record CreateOrderRequest(int CustomerId, IReadOnlyList<CreateOrderItem> Items);

public sealed record OrderItemDto(
    int Id,
    int ProductId,
    string? ProductName,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record OrderDto(
    int Id,
    int CustomerId,
    string? CustomerName,
    DateTime OrderDate,
    string Status,
    decimal TotalAmount,
    List<OrderItemDto> Items,
    decimal DiscountAmount,
    string? CouponCode,
    string PaymentStatus);
