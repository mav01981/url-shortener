using Microsoft.Data.Sqlite;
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
        {
            throw new InvalidAliasException($"Alias may only contain letters, numbers, and hyphens ({Alias.MinLength}–{Alias.MaxLength} characters).");
        }

        if (alias.IsReserved)
        {
            throw new InvalidAliasException($"The alias '{alias.Value}' is reserved.");
        }

        var entry = new ShortenedUrl
        {
            Alias = alias.Value,
            FullUrl = request.FullUrl
        };

        _db.ShortenedUrls.Add(entry);

        try
        {
            await _db.SaveChangesAsync(ct);

            return new ShortenUrlResponse
            {
                Alias = alias.Value,
                FullUrl = request.FullUrl,
                ShortUrl = $"{baseUrl}/{alias.Value}"
            };
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException
        {
            SqliteExtendedErrorCode: 2067
        })
        {
            // SQLite UNIQUE constraint violation
            throw new AliasAlreadyTakenException(alias.Value);
        }
    }

    public async Task<string?> GetFullUrlAsync(string alias, CancellationToken ct)
    {
        var key = Alias.Normalize(alias);

        var entry = await _db.ShortenedUrls
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Alias == key.Value, ct);

        return entry?.FullUrl;
    }

    public async Task<UrlListPage> GetAllAsync(string baseUrl, PageRequest page, CancellationToken ct)
    {
        var entries = _db.ShortenedUrls.AsNoTracking();

        var totalCount = await entries.CountAsync(ct);

        var items = await entries
            .OrderByDescending(u => u.CreatedAt)
            // Id breaks CreatedAt ties, so entries written in the same tick cannot shuffle between
            // pages — without it, one row could appear on two pages and another on none.
            .ThenByDescending(u => u.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Select(u => new UrlListItem
            {
                Alias = u.Alias,
                FullUrl = u.FullUrl,
                ShortUrl = $"{baseUrl}/{u.Alias}"
            })
            .ToListAsync(ct);

        return new UrlListPage
        {
            Items = items,
            Page = page.Page,
            PageSize = page.PageSize,
            TotalCount = totalCount
        };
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
