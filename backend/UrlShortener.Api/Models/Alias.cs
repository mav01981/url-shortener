using System.Buffers;
using System.Collections.Frozen;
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

    // What IsWellFormed accepts. Lowercase only: Value is always folded by Normalize or produced
    // by Generate, and the private constructor means nothing else can create an Alias.
    private static readonly SearchValues<char> AllowedChars =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789-");

    // Paths the app itself serves. An alias with one of these names is shadowed by the route:
    // GET /urls returns the list, never a redirect. Compared case-insensitively because ASP.NET
    // Core routing is, so "URLS" collides just the same.
    private static readonly FrozenSet<string> Reserved =
        new[] { "urls", "shorten", "swagger" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private Alias(string value) => Value = value;

    public string Value { get; }

    /// <summary>Whether this alias collides with a route the app serves.</summary>
    public bool IsReserved => Reserved.Contains(Value);

    /// <summary>Whether this alias is one the service will store.</summary>
    /// <remarks>
    /// ASCII only, deliberately. The alias travels in a Location header and is matched by proxy
    /// route patterns (nginx, Vite) that are ASCII: a Unicode letter would make the response fail
    /// on the header and the short link unreachable through the proxy. <see cref="char.IsLetterOrDigit"/>
    /// accepts Unicode letters, which is why this checks ranges instead.
    /// </remarks>
    public bool IsWellFormed =>
        Value.Length is >= MinLength and <= MaxLength
        && !Value.AsSpan().ContainsAnyExcept(AllowedChars);

    /// <summary>
    /// Normalises a raw alias to the form the service stores and looks up by: trimmed, with ASCII
    /// letters folded to lowercase. Does not validate: check <see cref="IsWellFormed"/> before
    /// storing the result.
    /// </summary>
    public static Alias Normalize(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);

        var trimmed = raw.Trim();
        return new Alias(HasUpperAscii(trimmed) ? FoldAscii(trimmed) : trimmed);
    }

    /// <summary>
    /// Generates a random alias that is not reserved. The result is always well-formed, lowercase
    /// and ASCII-only.
    /// </summary>
    public static Alias Generate()
    {
        string value;

        do
        {
            value = string.Create(GeneratedLength, Alphabet, static (dest, alphabet) =>
                RandomNumberGenerator.GetItems(alphabet.AsSpan(), dest));
        }
        while (Reserved.Contains(value));

        return new Alias(value);
    }

    public override string ToString() => Value;

    private static bool HasUpperAscii(string s) => s.AsSpan().IndexOfAnyInRange('A', 'Z') >= 0;

    private static string FoldAscii(string s) =>
        string.Create(s.Length, s, static (dest, src) =>
        {
            for (var i = 0; i < dest.Length; i++)
            {
                var c = src[i];
                dest[i] = c is >= 'A' and <= 'Z' ? (char)(c | 0x20) : c;
            }
        });
}