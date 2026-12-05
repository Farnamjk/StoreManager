using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StoreManager.Application.DTOs;
using StoreManager.Application.Services;

namespace StoreManager.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Route("api/[controller]")]
[Authorize]
public class CouponsController(ICouponService service) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
        => Ok(await service.ListAsync(new Application.Common.PagedQuery
        {
            Page = page, PageSize = pageSize, Search = search
        }, ct));

    [HttpGet("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<CouponReadDto>> Get(int id, CancellationToken ct)
        => Ok(await service.GetByIdAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<CouponReadDto>> Create(CreateCouponDto dto, CancellationToken ct)
    {
        var created = await service.CreateAsync(dto, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<CouponReadDto>> Update(int id, UpdateCouponDto dto, CancellationToken ct)
        => Ok(await service.UpdateAsync(id, dto, ct));

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Checks a coupon against an order subtotal without applying it.</summary>
    [HttpPost("validate")]
    public async Task<ActionResult<CouponValidationDto>> Validate(ValidateCouponRequestDto dto, CancellationToken ct)
        => Ok(await service.ValidateAsync(dto.Code, dto.Subtotal, ct));
}
