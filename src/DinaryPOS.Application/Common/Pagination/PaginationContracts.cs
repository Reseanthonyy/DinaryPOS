namespace DinaryPOS.Application.Common.Pagination;

public enum SortDirection
{
    Ascending = 0,
    Descending = 1,
}

public sealed record PageRequest(
    int PageNumber = 1,
    int? PageSize = 25,
    string? SortBy = null,
    SortDirection SortDirection = SortDirection.Ascending)
{
    public int NormalizedPageNumber => Math.Max(1, PageNumber);

    public int? NormalizedPageSize => PageSize is > 0 ? PageSize : null;
}

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int PageNumber,
    int? PageSize)
{
    public int TotalPages => PageSize is > 0
        ? Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize.Value))
        : 1;

    public int FirstItemIndex => TotalCount == 0
        ? 0
        : (PageSize is > 0 ? ((PageNumber - 1) * PageSize.Value) + 1 : 1);

    public int LastItemIndex => TotalCount == 0
        ? 0
        : (PageSize is > 0 ? Math.Min(PageNumber * PageSize.Value, TotalCount) : TotalCount);

    public bool HasPreviousPage => PageNumber > 1;

    public bool HasNextPage => PageNumber < TotalPages;
}
