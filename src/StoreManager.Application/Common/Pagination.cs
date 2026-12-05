namespace StoreManager.Application.Common;

/// <summary>One page of a list endpoint, with total counts for the client.</summary>
public class PagedResult<T>
{
    public required IReadOnlyList<T> Items { get; init; }
    public required int TotalCount { get; init; }
    public required int Page { get; init; }
    public required int PageSize { get; init; }
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

/// <summary>Shared list-query parameters: paging, search, sorting.</summary>
public class PagedQuery
{
    private int _page = 1;
    private int _pageSize = 20;

    public int Page
    {
        get => _page;
        set => _page = value < 1 ? 1 : value;
    }

    public int PageSize
    {
        get => _pageSize;
        set => _pageSize = value < 1 ? 20 : Math.Min(value, 100);
    }

    public string? Search { get; set; }

    /// <summary>Field to sort by, e.g. "name", "price", "createdAt".</summary>
    public string? SortBy { get; set; }

    /// <summary>"asc" or "desc". Default "asc".</summary>
    public string SortDir { get; set; } = "asc";
}
