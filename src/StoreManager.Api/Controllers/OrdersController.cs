using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StoreManager.Application.DTOs;
using StoreManager.Application.Services;
using StoreManager.Domain.Entities;

namespace StoreManager.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Route("api/[controller]")]
[Authorize]
public class OrdersController(IOrderService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] int? customerId = null,
        [FromQuery] OrderStatus? status = null,
        [FromQuery] string sortDir = "asc",
        CancellationToken ct = default)
        => Ok(await service.ListAsync(new OrderQuery
        {
            Page = page, PageSize = pageSize,
            CustomerId = customerId, Status = status, SortDir = sortDir
        }, ct));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderReadDto>> Get(int id, CancellationToken ct)
        => Ok(await service.GetByIdAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = "CanManageOrders")]
    public async Task<ActionResult<OrderReadDto>> Create(CreateOrderDto dto, CancellationToken ct)
    {
        var created = await service.CreateAsync(dto, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}/status")]
    [Authorize(Policy = "CanManageOrders")]
    public async Task<ActionResult<OrderReadDto>> UpdateStatus(int id, UpdateOrderDto dto, CancellationToken ct)
        => Ok(await service.UpdateStatusAsync(id, dto, ct));

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "CanManageOrders")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}
