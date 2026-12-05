using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StoreManager.Application.Common;
using StoreManager.Application.DTOs;
using StoreManager.Application.Services;

namespace StoreManager.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Route("api/[controller]")]
[Authorize(Policy = "AdminOnly")]
public class InventoryController(IInventoryService service) : ControllerBase
{
    /// <summary>Products whose stock is at or below their low-stock threshold.</summary>
    [HttpGet("low-stock")]
    public async Task<ActionResult> LowStock(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
        => Ok(await service.GetLowStockAsync(new PagedQuery { Page = page, PageSize = pageSize }, ct));

    /// <summary>Manually adjust stock (restock +, correction/write-off −). Recorded with a reason.</summary>
    [HttpPost("{productId:int}/adjust")]
    public async Task<ActionResult<StockAdjustmentReadDto>> Adjust(
        int productId, AdjustStockDto dto, CancellationToken ct)
    {
        var by = User.FindFirst(JwtRegisteredClaimNames.Email)?.Value
            ?? "admin";
        return Ok(await service.AdjustStockAsync(productId, dto.QuantityChange, dto.Reason, by, ct));
    }

    /// <summary>Adjustment history for one product.</summary>
    [HttpGet("{productId:int}/adjustments")]
    public async Task<ActionResult> Adjustments(
        int productId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
        => Ok(await service.ListAdjustmentsAsync(productId, new PagedQuery { Page = page, PageSize = pageSize }, ct));
}

public record AdjustStockDto(
    [Range(-1_000_000, 1_000_000)] int QuantityChange,
    [Required, StringLength(500)] string Reason);
