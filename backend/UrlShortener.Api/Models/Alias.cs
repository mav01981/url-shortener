using System.Security.Cryptography;

namespace UrlShortener.Api.Models;

/// <summary>
/// A short URL's alias — the key an entry is stored under and looked up by.
/// </summary>
/// <remarks>
/// Normalisation lives here rather than at each call site, so that an alias written by a shorten
/// request and an alias looked up by a redirect or a delete are always spelled the same way.
/// ShortenAsync used to store the trimmed value while the lookups matched the raw request value,
/// so a padded alias could be created and then never found again.
/// <para>
/// A well-formed alias is required to store an entry but not to look one up: a lookup key that
/// could never have been stored simply matches nothing, and callers report that as not found
/// rather than as a malformed request.
/// </para>
/// <para>
/// <see cref="ShortenedUrl.Alias"/> stays a plain string deliberately: the column, its unique
/// index, and the projections that read it then need no EF value converter, and the alias is
/// normalised on the way in and on the way out instead.
/// </para>
/// </remarks>
public sealed record Alias
{
    public const int MinLength = 2;
    public const int MaxLength = 64;

    // Lowercase + digits only: a subset of what IsWellFormed accepts, chosen so aliases are safe to
    // read aloud and to paste. Hyphens are deliberately excluded because a random draw could
    // produce leading, trailing, or doubled separators.
    private const string Alphabet = "abcdefghijklmnopqrstuvwxyz0123456789";

    // 36^7 ≈ 78 billion combinations — collisions stay negligible at this exercise's scale.
    private const int GeneratedLength = 7;

    private Alias(string value) => Value = value;

    public string Value { get; }

    /// <summary>
    /// Normalises an alias supplied by a caller. Does not validate: check <see cref="IsWellFormed"/>
    /// before storing the result.
    /// </summary>
    public static Alias Normalize(string? raw)
    {
        ArgumentNullException.ThrowIfNull(raw);

        return new Alias(raw.Trim());
    }

    /// <summary>A new random alias. Always <see cref="IsWellFormed"/>.</summary>
    public static Alias Generate()
    {
        // string.Create writes straight into the new string's buffer, so no intermediate char[] is
        // allocated. TState is the alphabet, keeping the lambda static (no closure).
        var value = string.Create(GeneratedLength, Alphabet, static (alias, alphabet) =>
        {
            for (var i = 0; i < alias.Length; i++)
            {
                alias[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
            }
        });

        return new Alias(value);
    }

    /// <summary>Whether this alias is one the service will store.</summary>
    public bool IsWellFormed =>
        Value.Length is >= MinLength and <= MaxLength
        && Value.All(static c => char.IsLetterOrDigit(c) || c == '-');

    public override string ToString() => Value;
}
