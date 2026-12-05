using Microsoft.Extensions.Configuration;
using StoreManager.Application.Interfaces;

namespace StoreManager.Infrastructure.Files;

/// <summary>
/// Stores product images under the configured folder (default
/// <c>uploads/product-images</c> next to the exe) and serves them from
/// <c>/files/product-images/{file}</c>. Only real image types are
/// accepted, the size is capped, and the file name is generated
/// server-side (no path traversal, no collisions).
/// </summary>
public sealed class ProductImageStore(IConfiguration configuration) : IProductImageStore
{
    private static readonly string[] AllowedContentTypes =
    {
        "image/jpeg", "image/png", "image/webp", "image/gif"
    };

    private static readonly Dictionary<string, string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif"
    };

    public async Task<string> StoreAsync(int productId, Stream content, long length, string fileName, string contentType, CancellationToken ct = default)
    {
        var maxBytes = configuration.GetValue("Files:MaxImageSizeMb", 5) * 1024L * 1024L;
        if (length > maxBytes)
            throw new InvalidOperationException($"Image is too large (max {maxBytes / 1024 / 1024} MB).");

        var extension = Path.GetExtension(fileName);
        if (!AllowedExtensions.TryGetValue(extension, out var expectedType)
            || !string.Equals(expectedType, contentType, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Only JPEG, PNG, WebP and GIF images are accepted.");

        var folder = configuration["Files:ProductImagesPath"] ?? "uploads/product-images";
        if (!Path.IsPathRooted(folder))
            folder = Path.Combine(AppContext.BaseDirectory, folder);
        Directory.CreateDirectory(folder);

        var storedName = $"{productId}-{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        var path = Path.Combine(folder, storedName);
        await using var fileStream = File.Create(path);
        await content.CopyToAsync(fileStream, ct);

        return $"/files/product-images/{storedName}";
    }
}
