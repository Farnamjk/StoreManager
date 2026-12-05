using StoreManager.Application.Common;

namespace StoreManager.Tests.Unit;

public class PaginationTests
{
    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(1, 10, 1)]
    [InlineData(95, 10, 10)]
    [InlineData(100, 10, 10)]
    [InlineData(101, 10, 11)]
    public void TotalPages_ComputedCorrectly(int totalCount, int pageSize, int expectedPages)
    {
        var result = new PagedResult<string>
        {
            Items = Array.Empty<string>(),
            TotalCount = totalCount,
            Page = 1,
            PageSize = pageSize
        };

        Assert.Equal(expectedPages, result.TotalPages);
    }

    [Fact]
    public void PagedQuery_ClampsInvalidValues()
    {
        var query = new PagedQuery { Page = 0, PageSize = 0 };
        Assert.Equal(1, query.Page);
        Assert.Equal(20, query.PageSize);

        query.PageSize = 500;
        Assert.Equal(100, query.PageSize);

        query.Page = -3;
        Assert.Equal(1, query.Page);
    }
}
