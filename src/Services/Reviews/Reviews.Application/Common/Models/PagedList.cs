namespace Reviews.Application.Common.Models;

/// <summary>Сторінка результатів із метаданими.</summary>
public class PagedList<T>
{
    public PagedList(IReadOnlyList<T> items, long totalCount, int page, int pageSize)
    {
        Items = items;
        TotalCount = totalCount;
        Page = page;
        PageSize = pageSize;
    }

    public IReadOnlyList<T> Items { get; }
    public long TotalCount { get; }
    public int Page { get; }
    public int PageSize { get; }
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasNext => Page < TotalPages;
    public bool HasPrevious => Page > 1;
}

/// <summary>Результат курсорної пагінації: наступна сторінка — після lastId.</summary>
public class CursorPage<T>
{
    public CursorPage(IReadOnlyList<T> items, string? nextCursor)
    {
        Items = items;
        NextCursor = nextCursor;
    }

    public IReadOnlyList<T> Items { get; }
    public string? NextCursor { get; }
    public bool HasMore => NextCursor is not null;
}
