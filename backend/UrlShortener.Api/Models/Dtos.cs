using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace UrlShortener.Api.Models;

// The single error body for the whole API: validation, domain errors, not-found and 500s.
public sealed record ErrorResponse([property: JsonPropertyName("error")] string Error);

public class ShortenUrlRequest
{
    [Required(ErrorMessage = "fullUrl is required.")]
    [MaxLength(HttpUrl.MaxLength, ErrorMessage = "fullUrl must not exceed 2048 characters.")]
    [HttpUrl]
    public string FullUrl { get; set; } = string.Empty;

    public string? CustomAlias { get; set; }
}

// Only http and https are accepted: the redirect must land on a web page, not on other schemes
// such as ftp or javascript. Matches the front end's URL check.
[AttributeUsage(AttributeTargets.Property)]
public sealed class HttpUrlAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) => HttpUrl.IsValid(value as string);

    // Pick the message from the value: ".NET" defaults to ErrorMessage, which would report a
    // URL that is only too long as malformed.
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext) =>
        HttpUrl.IsValid(value as string)
            ? ValidationResult.Success
            : new ValidationResult(HttpUrl.GetErrorMessage(value as string));
}

public class ShortenUrlResponse
{
    public required string ShortUrl { get; set; }
    public required string Alias { get; set; }
    public required string FullUrl { get; set; }
}

public class UrlListItem
{
    public required string Alias { get; set; }
    public required string FullUrl { get; set; }
    public required string ShortUrl { get; set; }
}

public class UrlListPage
{
    public required IReadOnlyList<UrlListItem> Items { get; init; }
    public required int Page { get; init; }
    public required int PageSize { get; init; }
    public required int TotalCount { get; init; }

    // Computed, so it cannot disagree with the counts it is derived from. The whole-number
    // arithmetic rounds up without floating point; PageSize is validated positive at startup.
    public int TotalPages => PageSize <= 0 ? 0 : (TotalCount + PageSize - 1) / PageSize;
}
