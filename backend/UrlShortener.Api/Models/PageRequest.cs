namespace UrlShortener.Api.Models;

/// <summary>
/// One page of a list: a one-based page number and how many rows it holds.
/// </summary>
public readonly record struct PageRequest(int Page, int PageSize)
{
    /// <summary>Rows to skip to reach the start of this page.</summary>
    /// <remarks>
    /// Computed in <see cref="long"/> and clamped: a huge page number would otherwise overflow
    /// <see cref="int"/> and wrap to a negative skip, which returns the first page's rows under
    /// the requested page number.
    /// </remarks>
    public int Skip => (int)Math.Min((long)(Page - 1) * PageSize, int.MaxValue);
}
