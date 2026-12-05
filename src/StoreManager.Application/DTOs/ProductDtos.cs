using System.ComponentModel.DataAnnotations;

namespace StoreManager.Application.DTOs;

public record ProductReadDto(
    int Id,
    string Name,
    string Description,
    string Sku,
    decimal Price,
    int StockQuantity,
    int CategoryId,
    string? CategoryName,
    DateTime CreatedAt,
    byte[]? RowVersion,
    string? ImageUrl = null);

public record CreateProductDto(
    [Required, StringLength(120)] string Name,
    [StringLength(1000)] string Description,
    [Required, StringLength(40)] string Sku,
    [Range(0.01, 1_000_000)] decimal Price,
    [Range(0, int.MaxValue)] int StockQuantity,
    [Range(1, int.MaxValue)] int CategoryId);

public record UpdateProductDto(
    [Required, StringLength(120)] string Name,
    [StringLength(1000)] string Description,
    [Required, StringLength(40)] string Sku,
    [Range(0.01, 1_000_000)] decimal Price,
    [Range(0, int.MaxValue)] int StockQuantity,
    [Range(1, int.MaxValue)] int CategoryId,
    byte[]? RowVersion = null);
