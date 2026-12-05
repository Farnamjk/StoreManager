namespace StoreManager.Application.Common;

/// <summary>Cache key prefixes. Every service that mutates a cached entity must invalidate the matching prefix.</summary>
public static class CacheKeys
{
    public const string Products = "products:";
}
