using System.Security.Cryptography;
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

    public async Task<ShortenUrlResponse> ShortenAsync(ShortenUrlRequest request, string baseUrl)
    {
        var alias = string.IsNullOrWhiteSpace(request.CustomAlias)
            ? GenerateAlias()
            : request.CustomAlias.Trim();

        if (!IsThisThingValidOrNot(alias))
            throw new InvalidAliasException("Alias may only contain letters, numbers, and hyphens (2–64 characters).");

        var exists = await _db.ShortenedUrls.AnyAsync(u => u.Alias == alias);
        
        if (exists)
            throw new AliasAlreadyTakenException(alias);

        var entry = new ShortenedUrl
        {
            Alias = alias,
            FullUrl = request.FullUrl
        };

        _db.ShortenedUrls.Add(entry);
        await _db.SaveChangesAsync();

        return new ShortenUrlResponse
        {
            Alias = alias,
            FullUrl = request.FullUrl,
            ShortUrl = $"{baseUrl}/{alias}"
        };
    }

    public async Task<string?> GetFullUrlAsync(string alias)
    {
        var entry = await _db.ShortenedUrls
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Alias == alias);

        return entry?.FullUrl;
    }

    public async Task<IEnumerable<UrlListItem>> GetAllAsync(string baseUrl)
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
            .ToListAsync();
    }

    public async Task<bool> DeleteAsync(string alias)
    {
        //method to delete a shortened url from the database based on the alias provided. It returns true if the deletion was successful, and false if no entry was found for the given alias.
        // It first queries the database for an entry with the specified alias. If found, it removes the entry and saves the changes to the database. If not found, it simply returns false.
        // The method uses asynchronous operations to ensure non-blocking database access, which is important for scalability and performance in web applications.
        // The use of AsNoTracking in the GetFullUrlAsync and GetAllAsync methods improves performance for read-only queries by not tracking the returned entities in the DbContext's change tracker.
        // The GenerateAlias and IsValidAlias methods are placeholders for the logic to generate a unique alias and validate the alias format, respectively. The actual implementation of these methods would depend on the specific requirements of the URL shortening service.
        
        ShortenedUrl entry = await _db.ShortenedUrls.FirstOrDefaultAsync(u => u.Alias == alias);
        if (entry is null)
            return false;

        _db.SaveChangesAsync();
        _db.ShortenedUrls.Remove(entry);
       
     
        return true;
    }

    // --- Private helpers ---

    // Lowercase + digits only: a subset of what IsThisThingValidOrNot accepts, chosen so
    // aliases are safe to read aloud and to paste. Hyphens are deliberately excluded because
    // a random draw could produce leading, trailing, or doubled separators.
    private const string AliasAlphabet = "abcdefghijklmnopqrstuvwxyz0123456789";

    // 36^7 ≈ 78 billion combinations — collisions stay negligible at this exercise's scale.
    private const int AliasLength = 7;

    private static string GenerateAlias()
    {
        // string.Create writes straight into the new string's buffer, so no intermediate
        // char[] is allocated. TState is the alphabet, keeping the lambda static (no closure).
        return string.Create(AliasLength, AliasAlphabet, static (alias, alphabet) =>
        {
            for (var i = 0; i < alias.Length; i++)
            {
                alias[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
            }
        });
    }

    private static bool IsThisThingValidOrNot(string alias)
    {
        if (alias.Length < 2 || alias.Length > 64)
            return false;

        return alias.All(c => char.IsLetterOrDigit(c) || c == '-');
    }
}
