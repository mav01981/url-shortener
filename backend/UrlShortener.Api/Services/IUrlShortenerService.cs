using UrlShortener.Api.Models;

namespace UrlShortener.Api.Services;

public interface IUrlShortenerService
{
    /// <summary>
    /// Shortens the given full URL and returns a response containing the alias, full URL, and the constructed short URL based on the provided base URL. If a custom alias is provided, it will be used; otherwise, a random alias will be generated. Throws an exception if the alias is invalid or already taken.
    /// </summary>
    /// <param name="request"></param>
    /// <param name="baseUrl"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    Task<ShortenUrlResponse> ShortenAsync(ShortenUrlRequest request, string baseUrl, CancellationToken ct);

    /// <summary>
    /// Retrieves the full URL associated with the given alias from the database. If no entry is found for the alias, it returns null.
    /// </summary>
    /// <param name="alias"></param>
    /// <param name="ct">Cancels the lookup, e.g. when the client disconnects.</param>
    /// <returns></returns>
    Task<string?> GetFullUrlAsync(string alias, CancellationToken ct);

    /// <summary>
    /// Retrieves all shortened URL entries from the database, ordered by creation date in descending order. Each entry includes the alias, full URL, and the constructed short URL based on the provided base URL.
    /// </summary>
    /// <param name="baseUrl"></param>
    /// <param name="ct">Cancels the query, e.g. when the client disconnects.</param>
    /// <returns></returns>
    Task<IEnumerable<UrlListItem>> GetAllAsync(string baseUrl, CancellationToken ct);

    /// <summary>
    /// Deletes the entry that has the given alias, if there is one.
    /// </summary>
    /// <returns><see langword="true"/> when a row was deleted, <see langword="false"/> when no entry had that alias.</returns>
    Task<bool> DeleteAsync(string alias, CancellationToken ct);
}
