namespace UrlShortener.Api.Models;

/// <summary>
/// The single URL rule for the API: absolute http or https with a host, at most
/// <see cref="MaxLength"/> characters. Used by model validation.
/// </summary>
public static class HttpUrl
{
    // Matches the ShortenedUrl.FullUrl column length. SQLite does not enforce column lengths, so
    // the limit is checked here (on the raw value and on the stored canonical form) and on the
    // request DTO.
    public const int MaxLength = 2048;

    public const string ErrorMessage = "fullUrl must be a valid URL.";

    public static string TooLongMessage => $"fullUrl must not exceed {MaxLength} characters.";

    /// <summary>
    /// Whether the value is a valid URL whose stored canonical form also fits in
    /// <see cref="MaxLength"/> characters.
    /// </summary>
    public static bool IsValid(string? value) =>
        value is not null
        && value.Length <= MaxLength
        && TryParse(value, out var uri)
        && ToCanonical(uri).Length <= MaxLength;

    /// <summary>Returns the validation message that matches why <paramref name="value"/> was rejected.</summary>
    public static string GetErrorMessage(string? value)
    {
        if (value is null) return ErrorMessage;
        if (value.Length > MaxLength) return TooLongMessage;
        if (TryParse(value, out var uri) && ToCanonical(uri).Length > MaxLength) return TooLongMessage;
        return ErrorMessage;
    }

    /// <summary>
    /// Returns the URL in its ASCII-only canonical form: the path and query are percent-encoded
    /// and an internationalised host is converted to punycode. The stored value goes into a
    /// Location header, which cannot carry raw non-ASCII characters.
    /// </summary>
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length > MaxLength)
        {
            throw new ArgumentException(TooLongMessage, nameof(value));
        }

        if (!TryParse(value, out var uri))
        {
            throw new ArgumentException(ErrorMessage, nameof(value));
        }

        var canonical = ToCanonical(uri);

        if (canonical.Length > MaxLength)
        {
            throw new ArgumentException(TooLongMessage, nameof(value));
        }

        return canonical;
    }

    private static string ToCanonical(Uri uri)
    {
        // AbsoluteUri keeps a Unicode host as written, so swap it for the punycode form.
        var builder = new UriBuilder(uri) { Host = uri.IdnHost };
        return builder.Uri.AbsoluteUri;
    }

    private static bool TryParse(string? value, out Uri uri)
    {
        if (value is not null
            && Uri.TryCreate(value, UriKind.Absolute, out var parsed)
            && (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps)
            && !string.IsNullOrEmpty(parsed.Host))
        {
            uri = parsed;
            return true;
        }

        uri = null!;
        return false;
    }
}
