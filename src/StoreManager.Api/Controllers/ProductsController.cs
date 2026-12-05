using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Application.Services;

namespace StoreManager.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Route("api/[controller]")]
[Authorize]
public class ProductsController(IProductService service, IProductImageStore images) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] int? categoryId = null,
        [FromQuery] decimal? minPrice = null,
        [FromQuery] decimal? maxPrice = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] string sortDir = "asc",
        CancellationToken ct = default)
    {
        var result = await service.ListAsync(new ProductQuery
        {
            Page = page, PageSize = pageSize, Search = search,
            CategoryId = categoryId, MinPrice = minPrice, MaxPrice = maxPrice,
            SortBy = sortBy, SortDir = sortDir
        }, ct);
        return Ok(result);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProductReadDto>> Get(int id, CancellationToken ct)
        => Ok(await service.GetByIdAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = "CanManageProducts")]
    public async Task<ActionResult<ProductReadDto>> Create(CreateProductDto dto, CancellationToken ct)
    {
        var created = await service.CreateAsync(dto, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "CanManageProducts")]
    public async Task<ActionResult<ProductReadDto>> Update(int id, UpdateProductDto dto, CancellationToken ct)
        => Ok(await service.UpdateAsync(id, dto, ct));

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "CanManageProducts")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Undoes a soft delete.</summary>
    [HttpPost("{id:int}/restore")]
    [Authorize(Policy = "CanManageProducts")]
    public async Task<ActionResult<ProductReadDto>> Restore(int id, CancellationToken ct)
        => Ok(await service.RestoreAsync(id, ct));

    /// <summary>
    /// Uploads a product image (JPEG/PNG/WebP/GIF, max 5 MB). The file is
    /// stored under the configured images folder and served from
    /// /files/product-images/{file}; the product's ImageUrl is updated.
    /// </summary>
    [HttpPost("{id:int}/image")]
    [Authorize(Policy = "CanManageProducts")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ActionResult<ProductReadDto>> UploadImage(
        int id, IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest("No file was uploaded.");

        await using var stream = file.OpenReadStream();
        var url = await images.StoreAsync(id, stream, file.Length, file.FileName, file.ContentType, ct);
        return Ok(await service.SetImageUrlAsync(id, url, ct));
    }
}
