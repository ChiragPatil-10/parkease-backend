namespace ParkEase.Notification.Application.Mapping;

public static class HistoryPaging
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize     = 50;

    /// <summary>page &gt;= 1, pageSize in 1..50.</summary>
    public static (int Page, int PageSize) Clamp(int page, int pageSize)
        => (Math.Max(page, 1), Math.Clamp(pageSize, 1, MaxPageSize));
}
