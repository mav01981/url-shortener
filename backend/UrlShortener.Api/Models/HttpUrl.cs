namespace UrlShortener.Api.Models;

/// <summary>
/// The single URL rule for the API: absolute http or https with a host. Used by model validation.
/// </summary>
public static class HttpUrl
{
    public const string ErrorMessage = "fullUrl must be a valid URL.";

    public static bool IsValid(string? value) =>
        value is not null
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && !string.IsNullOrEmpty(uri.Host);
}
