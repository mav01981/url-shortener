using Microsoft.EntityFrameworkCore;
using UrlShortener.Api.Data;
using UrlShortener.Api.Exceptions;
using UrlShortener.Api.Models;

namespace UrlShortener.Api.Services;

public class UrlShortenerService : IUrlShortenerService
{
    private readonly AppDbContext _db;

    public UrlShortenerService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<ShortenUrlResponse> ShortenAsync(ShortenUrlRequest request, string baseUrl, CancellationToken ct)
    {
        var alias = string.IsNullOrWhiteSpace(request.CustomAlias)
            ? Alias.Generate()
            : Alias.Normalize(request.CustomAlias);

        if (!alias.IsWellFormed)
            throw new InvalidAliasException($"Alias may only contain letters, numbers, and hyphens ({Alias.MinLength}–{Alias.MaxLength} characters).");

        var exists = await _db.ShortenedUrls.AnyAsync(u => u.Alias == alias.Value, ct);

        if (exists)
            throw new AliasAlreadyTakenException(alias.Value);

        var entry = new ShortenedUrl
        {
            Alias = alias.Value,
            FullUrl = request.FullUrl
        };

        _db.ShortenedUrls.Add(entry);
        await _db.SaveChangesAsync(ct);

        return new ShortenUrlResponse
        {
            Alias = alias.Value,
            FullUrl = request.FullUrl,
            ShortUrl = $"{baseUrl}/{alias.Value}"
        };
    }

    public async Task<string?> GetFullUrlAsync(string alias, CancellationToken ct)
    {
        var key = Alias.Normalize(alias);

        var entry = await _db.ShortenedUrls
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Alias == key.Value, ct);

        return entry?.FullUrl;
    }

    public async Task<IEnumerable<UrlListItem>> GetAllAsync(string baseUrl, CancellationToken ct)
    {
        return await _db.ShortenedUrls
            .AsNoTracking()
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new UrlListItem
            {
                Alias = u.Alias,
                FullUrl = u.FullUrl,
                ShortUrl = $"{baseUrl}/{u.Alias}"
            })
            .ToListAsync(ct);
    }

    public async Task<bool> DeleteAsync(string alias, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var key = Alias.Normalize(alias);

        var deleted = await _db.ShortenedUrls
            .Where(u => u.Alias == key.Value)
            .ExecuteDeleteAsync(ct);

        return deleted > 0;
    }
}
