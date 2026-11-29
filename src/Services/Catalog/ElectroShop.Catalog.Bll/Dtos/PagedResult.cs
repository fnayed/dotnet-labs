namespace ElectroShop.Catalog.Bll.Dtos;

/// <summary>
/// Контракт відповіді для колекцій: елементи сторінки + метадані пагінації.
/// totalCount рахує БД по ВСІХ записах фільтра, а не по сторінці.
/// </summary>
public class PagedResult<T>
{
    public PagedResult(IReadOnlyList<T> items, int totalCount, int page, int pageSize)
    {
        Items = items;
        TotalCount = totalCount;
        Page = page;
        PageSize = pageSize;
    }

    public IReadOnlyList<T> Items { get; }
    public int TotalCount { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNext => Page < TotalPages;
    public bool HasPrevious => Page > 1;
}
