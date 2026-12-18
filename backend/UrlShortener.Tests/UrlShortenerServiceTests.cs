using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using UrlShortener.Api.Data;
using UrlShortener.Api.Exceptions;
using UrlShortener.Api.Models;
using UrlShortener.Api.Services;
using Xunit;

namespace UrlShortener.Tests;

public class UrlShortenerServiceTests : IDisposable
{
    private readonly string _connectionString;
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly UrlShortenerService _sut;
    private const string BaseUrl = "http://localhost:8080";

    // These tests exercise behaviour, not cancellation, so they pass a token that can never be
    // cancelled; the tests below that do care pass their own.
    private static readonly CancellationToken _ct = CancellationToken.None;

    public UrlShortenerServiceTests()
    {
        // SQLite, not the InMemory provider: InMemory cannot translate ExecuteDeleteAsync, which
        // DeleteAsync uses to remove a row in one statement. SQLite also enforces the unique index
        // on Alias, so a duplicate that the real database would reject cannot slip through here.
        // Shared cache so a second connection can reach the same in-memory database (the race test
        // needs a competing writer); this keeper connection keeps the database alive.
        _connectionString = $"Data Source=file:urltests-{Guid.NewGuid()}?mode=memory&cache=shared";
        _connection = new SqliteConnection(_connectionString);
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();
        _sut = new UrlShortenerService(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    // --- ShortenAsync ---

    [Fact]
    public async Task ShortenAsync_WithValidUrl_ReturnsShortUrl()
    {
        var request = new ShortenUrlRequest { FullUrl = "https://example.com/very/long/path" };

        var result = await _sut.ShortenAsync(request, BaseUrl, _ct);

        result.ShortUrl.Should().StartWith(BaseUrl + "/");
        result.FullUrl.Should().Be(request.FullUrl);
        result.Alias.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ShortenAsync_WithCustomAlias_UsesProvidedAlias()
    {
        var request = new ShortenUrlRequest
        {
            FullUrl = "https://example.com",
            CustomAlias = "my-alias"
        };

        var result = await _sut.ShortenAsync(request, BaseUrl, _ct);

        result.Alias.Should().Be("my-alias");
        result.ShortUrl.Should().Be($"{BaseUrl}/my-alias");
    }

    [Fact]
    public async Task ShortenAsync_WithDuplicateAlias_ThrowsAliasAlreadyTakenException()
    {
        var request = new ShortenUrlRequest
        {
            FullUrl = "https://example.com",
            CustomAlias = "duplicate"
        };
        await _sut.ShortenAsync(request, BaseUrl, _ct);

        var secondRequest = new ShortenUrlRequest
        {
            FullUrl = "https://another.com",
            CustomAlias = "duplicate"
        };

        await _sut.Invoking(s => s.ShortenAsync(secondRequest, BaseUrl, _ct))
            .Should().ThrowAsync<AliasAlreadyTakenException>()
            .WithMessage("*duplicate*");
    }

    [Theory]
    [InlineData("a")]          // too short (1 char)
    [InlineData("this-alias-is-way-too-long-to-be-accepted-by-the-service-because-it-exceeds-64-characters")]
    [InlineData("bad alias")]  // contains space
    [InlineData("bad/alias")]  // contains slash
    public async Task ShortenAsync_WithInvalidAlias_ThrowsInvalidAliasException(string alias)
    {
        var request = new ShortenUrlRequest
        {
            FullUrl = "https://example.com",
            CustomAlias = alias
        };

        await _sut.Invoking(s => s.ShortenAsync(request, BaseUrl, _ct))
            .Should().ThrowAsync<InvalidAliasException>();
    }

    [Fact]
    public async Task ShortenAsync_WithNonAsciiAlias_ThrowsInvalidAliasException()
    {
        var request = new ShortenUrlRequest { FullUrl = "https://example.com", CustomAlias = "café" };

        await _sut.Invoking(s => s.ShortenAsync(request, BaseUrl, _ct))
            .Should().ThrowAsync<InvalidAliasException>();
    }

    [Theory]
    [InlineData("urls")]
    [InlineData("shorten")]
    [InlineData("URLS")]
    public async Task ShortenAsync_WithReservedAlias_ThrowsInvalidAliasException(string alias)
    {
        var request = new ShortenUrlRequest { FullUrl = "https://example.com", CustomAlias = alias };

        await _sut.Invoking(s => s.ShortenAsync(request, BaseUrl, _ct))
            .Should().ThrowAsync<InvalidAliasException>()
            .WithMessage("*reserved*");
    }

    [Fact]
    public async Task ShortenAsync_GeneratesUniqueAliasEachTime()
    {
        var r1 = await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://one.com" }, BaseUrl, _ct);
        var r2 = await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://two.com" }, BaseUrl, _ct);

        r1.Alias.Should().NotBe(r2.Alias);
    }

    [Fact]
    public async Task ShortenAsync_GeneratedAlias_ObeysDocumentedAliasRules()
    {
        // Arrange & Act
        var result = await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://example.com" }, BaseUrl, _ct);

        // Assert
        result.Alias.Length.Should().BeInRange(2, 64);
        result.Alias.AsEnumerable().Should().OnlyContain(c => char.IsLetterOrDigit(c) || c == '-');
    }

    // --- GetFullUrlAsync ---

    [Fact]
    public async Task GetFullUrlAsync_WithExistingAlias_ReturnsFullUrl()
    {
        await _sut.ShortenAsync(new ShortenUrlRequest
        {
            FullUrl = "https://example.com",
            CustomAlias = "test-alias"
        }, BaseUrl, _ct);

        var result =  await _sut.GetFullUrlAsync("test-alias", _ct);

        result.Should().Be("https://example.com/");
    }

    [Fact]
    public async Task ShortenAsync_WithNonAsciiPathAndIdnHost_StoresTheEncodedUrl()
    {
        var request = new ShortenUrlRequest
        {
            FullUrl = "https://münchen.example/café?name=naïve",
            CustomAlias = "encoded"
        };

        var result = await _sut.ShortenAsync(request, BaseUrl, _ct);

        const string expected = "https://xn--mnchen-3ya.example/caf%C3%A9?name=na%C3%AFve";
        result.FullUrl.Should().Be(expected);
        (await _sut.GetFullUrlAsync("encoded", _ct)).Should().Be(expected);
    }

    [Fact]
    public async Task GetFullUrlAsync_WithUnknownAlias_ReturnsNull()
    {
        var result = await _sut.GetFullUrlAsync("nonexistent", _ct);

        result.Should().BeNull();
    }

    // --- GetAllAsync ---

    [Fact]
    public async Task GetAllAsync_ReturnsAllUrls()
    {
        await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://one.com", CustomAlias = "one" }, BaseUrl, _ct);
        await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://two.com", CustomAlias = "two" }, BaseUrl, _ct);

        var results = (await _sut.GetAllAsync(BaseUrl, new PageRequest(1, 100), _ct)).Items;

        results.Should().HaveCount(2);
        results.Should().Contain(r => r.Alias == "one");
        results.Should().Contain(r => r.Alias == "two");
    }

    [Fact]
    public async Task GetAllAsync_EachItemHasCorrectShortUrl()
    {
        await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://example.com", CustomAlias = "abc" }, BaseUrl, _ct);

        var results = (await _sut.GetAllAsync(BaseUrl, new PageRequest(1, 100), _ct)).Items;

        results.Single().ShortUrl.Should().Be($"{BaseUrl}/abc");
    }

    [Fact]
    public async Task GetAllAsync_WhenEmpty_ReturnsEmptyList()
    {
        var results = await _sut.GetAllAsync(BaseUrl, new PageRequest(1, 100), _ct);

        results.Items.Should().BeEmpty();
    }

    // --- Paging ---

    [Fact]
    public async Task GetAllAsync_WithPageSizeTwo_SplitsNewestFirstAcrossPages()
    {
        await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://one.com", CustomAlias = "one" }, BaseUrl, _ct);
        await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://two.com", CustomAlias = "two" }, BaseUrl, _ct);
        await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://three.com", CustomAlias = "three" }, BaseUrl, _ct);

        var first = await _sut.GetAllAsync(BaseUrl, new PageRequest(1, 2), _ct);
        var second = await _sut.GetAllAsync(BaseUrl, new PageRequest(2, 2), _ct);

        // Newest first, with Id deciding the order when all three writes share a clock tick.
        first.Items.Select(u => u.Alias).Should().Equal("three", "two");
        first.Page.Should().Be(1);
        first.TotalCount.Should().Be(3);
        first.TotalPages.Should().Be(2);

        second.Items.Select(u => u.Alias).Should().Equal("one");
        second.Page.Should().Be(2);
        second.TotalPages.Should().Be(2);
    }

    [Fact]
    public async Task GetAllAsync_PastTheLastPage_ReturnsEmptyList()
    {
        await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://one.com", CustomAlias = "only" }, BaseUrl, _ct);

        var results = await _sut.GetAllAsync(BaseUrl, new PageRequest(2, 10), _ct);

        results.Items.Should().BeEmpty();
        // The totals still describe the whole collection, not the empty page.
        results.TotalCount.Should().Be(1);
        results.TotalPages.Should().Be(1);
    }

    // --- DeleteAsync ---

    [Fact]
    public async Task DeleteAsync_WithExistingAlias_ReturnsTrueAndRemovesEntry()
    {
        await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://example.com", CustomAlias = "to-delete" }, BaseUrl, _ct);

        var deleted = await _sut.DeleteAsync("to-delete", _ct);
        var afterDelete = await _sut.GetFullUrlAsync("to-delete", _ct);

        deleted.Should().BeTrue();
        afterDelete.Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_WithUnknownAlias_ReturnsFalse()
    {
        var result = await _sut.DeleteAsync("ghost", _ct);

        result.Should().BeFalse();
    }

    // The three alias paths must agree on what an alias is: a padded alias is stored trimmed, so a
    // padded lookup has to find it. These used to diverge — ShortenAsync trimmed, lookups didn't.

    [Fact]
    public async Task ShortenAsync_WithPaddedAlias_StoresTheNormalisedAlias()
    {
        var result = await _sut.ShortenAsync(
            new ShortenUrlRequest { FullUrl = "https://example.com", CustomAlias = "  padded  " },
            BaseUrl, _ct);

        result.Alias.Should().Be("padded");
        result.ShortUrl.Should().Be($"{BaseUrl}/padded");
    }

    [Fact]
    public async Task GetFullUrlAsync_WithPaddedAlias_FindsTheNormalisedEntry()
    {
        await _sut.ShortenAsync(
            new ShortenUrlRequest { FullUrl = "https://example.com", CustomAlias = "padded" },
            BaseUrl, _ct);

        var result = await _sut.GetFullUrlAsync("  padded  ", _ct);

        result.Should().Be("https://example.com/");
    }

    [Fact]
    public async Task DeleteAsync_WithPaddedAlias_DeletesTheNormalisedEntry()
    {
        await _sut.ShortenAsync(
            new ShortenUrlRequest { FullUrl = "https://example.com", CustomAlias = "padded" },
            BaseUrl, _ct);

        var deleted = await _sut.DeleteAsync("  padded  ", _ct);

        deleted.Should().BeTrue();
    }

    // Seeded with a neighbouring alias so a predicate that is loosened to StartsWith or Contains, or
    // dropped altogether, deletes a row it shouldn't and fails here.
    [Fact]
    public async Task DeleteAsync_RemovesOnlyTheNamedAlias()
    {
        await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://keep.com", CustomAlias = "keep" }, BaseUrl, _ct);
        await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://remove.com", CustomAlias = "remove-me" }, BaseUrl, _ct);
        await _sut.ShortenAsync(new ShortenUrlRequest { FullUrl = "https://also-keep.com", CustomAlias = "remove-me-too" }, BaseUrl, _ct);

        var deleted = await _sut.DeleteAsync("remove-me", _ct);

        deleted.Should().BeTrue();
        (await _sut.GetFullUrlAsync("remove-me", _ct)).Should().BeNull();
        (await _sut.GetFullUrlAsync("keep", _ct)).Should().Be("https://keep.com/");
        (await _sut.GetFullUrlAsync("remove-me-too", _ct)).Should().Be("https://also-keep.com/");
    }

    // --- Cancellation ---

    [Fact]
    public async Task ShortenAsync_WithCancelledToken_ThrowsAndStoresNothing()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await _sut.Invoking(s => s.ShortenAsync(
                new ShortenUrlRequest { FullUrl = "https://example.com", CustomAlias = "never" },
                BaseUrl,
                cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();

        (await _sut.GetFullUrlAsync("never", _ct)).Should().BeNull();
    }

    [Fact]
    public async Task GetAllAsync_WithCancelledToken_Throws()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await _sut.Invoking(s => s.GetAllAsync(BaseUrl, new PageRequest(1, 20), cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task GetFullUrlAsync_WithCancelledToken_Throws()
    {
        await _sut.ShortenAsync(
            new ShortenUrlRequest { FullUrl = "https://example.com", CustomAlias = "cancel-me" }, BaseUrl, _ct);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await _sut.Invoking(s => s.GetFullUrlAsync("cancel-me", cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    // --- Concurrency ---

    // Another request commits the same alias just before this context's insert runs. The unique
    // index rejects ours; the service must still report "already taken" (a 400), not let the
    // DbUpdateException escape as a 500.
    [Fact]
    public async Task ShortenAsync_WhenAnotherRequestTakesTheAliasBeforeSave_ThrowsAliasAlreadyTakenException()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(new InsertCollidingAliasInterceptor(_connectionString, "raced"))
            .Options;
        await using var db = new AppDbContext(options);
        var sut = new UrlShortenerService(db);
        var request = new ShortenUrlRequest { FullUrl = "https://example.com", CustomAlias = "raced" };

        await sut.Invoking(s => s.ShortenAsync(request, BaseUrl, _ct))
            .Should().ThrowAsync<AliasAlreadyTakenException>()
            .WithMessage("*raced*");
    }

    // Runs inside SaveChangesAsync, just before the insert. Writes the colliding row from a
    // separate connection, the way a concurrent request would.
    private sealed class InsertCollidingAliasInterceptor(string connectionString, string alias) : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options;
            await using var other = new AppDbContext(options);
            other.ShortenedUrls.Add(new ShortenedUrl { Alias = alias, FullUrl = "https://winner.example" });
            await other.SaveChangesAsync(cancellationToken);
            return result;
        }
    }
}
