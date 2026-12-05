namespace StoreManager.Application.DTOs;

public record NotificationReadDto(
    int Id,
    string Title,
    string Message,
    string Type,
    bool IsRead,
    DateTime CreatedAt,
    int? RelatedOrderId);

public record PaymentReadDto(
    int Id,
    int OrderId,
    string Provider,
    string TransactionId,
    decimal Amount,
    string Status,
    DateTime CreatedAt);

public record StockAdjustmentReadDto(
    int Id,
    int ProductId,
    string? ProductName,
    int QuantityChange,
    string Reason,
    string CreatedBy,
    DateTime CreatedAt);
