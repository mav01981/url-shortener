namespace UrlShortener.Api.Models;

/// <summary>
/// One page of a list: a one-based page number and how many rows it holds.
/// </summary>
public readonly record struct PageRequest(int Page, int PageSize)
{
    /// <summary>Rows to skip to reach the start of this page.</summary>
    public int Skip => (Page - 1) * PageSize;
}