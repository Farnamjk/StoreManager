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
[Authorize]
public class CategoriesController(ICategoryService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] string sortDir = "asc",
        CancellationToken ct = default)
        => Ok(await service.ListAsync(new PagedQuery
        {
            Page = page, PageSize = pageSize, Search = search, SortDir = sortDir
        }, ct));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<CategoryReadDto>> Get(int id, CancellationToken ct)
        => Ok(await service.GetByIdAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = "CanManageCategories")]
    public async Task<ActionResult<CategoryReadDto>> Create(CreateCategoryDto dto, CancellationToken ct)
    {
        var created = await service.CreateAsync(dto, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "CanManageCategories")]
    public async Task<ActionResult<CategoryReadDto>> Update(int id, UpdateCategoryDto dto, CancellationToken ct)
        => Ok(await service.UpdateAsync(id, dto, ct));

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "CanManageCategories")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Undoes a soft delete.</summary>
    [HttpPost("{id:int}/restore")]
    [Authorize(Policy = "CanManageCategories")]
    public async Task<ActionResult<CategoryReadDto>> Restore(int id, CancellationToken ct)
        => Ok(await service.RestoreAsync(id, ct));
}
