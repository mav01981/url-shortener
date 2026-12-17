namespace UrlShortener.Api.Options;

/// <summary>
/// How many entries <c>GET /urls</c> returns per page. Bound from the "Paging" configuration section.
/// </summary>
public sealed class PagingOptions
{
    public const string SectionName = "Paging";

    public int PageSize { get; set; } = 20;
}