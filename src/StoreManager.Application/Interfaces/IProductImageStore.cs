namespace StoreManager.Application.Interfaces;

/// <summary>
/// Stores product images on disk (under the configured images folder)
/// and returns the public URL they are served from.
/// </summary>
public interface IProductImageStore
{
    /// <summary>Validates (type/size) and stores the image; returns its public URL.</summary>
    Task<string> StoreAsync(int productId, Stream content, long length, string fileName, string contentType, CancellationToken ct = default);
}
