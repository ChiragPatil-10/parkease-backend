namespace ParkEase.Auth.Application.Services;

/// <summary>Admin list paging: page at least 1, pageSize within 1..50.</summary>
public static class Paging
{
    public const int MaxPageSize = 50;

    public static (int Page, int PageSize) Clamp(int page, int pageSize)
        => (Math.Max(1, page), Math.Clamp(pageSize, 1, MaxPageSize));

    public static int TotalPages(int total, int pageSize)
        => (int)Math.Ceiling(total / (double)pageSize);
}
