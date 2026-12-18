using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using UrlShortener.Api.Data;
using UrlShortener.Api.Models;
using UrlShortener.Api.Options;
using Xunit;

namespace UrlShortener.Tests;

public sealed class UrlsControllerIntegrationTestsFactory : WebApplicationFactory<Program>
{
    private SqliteConnection? _connection;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            var descriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
            if (descriptor != null)
                services.Remove(descriptor);

            // Kept open for the lifetime of the factory: an in-memory SQLite database
            // disappears when its last connection closes.
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();

            services.AddSingleton(_connection);
            services.AddDbContext<AppDbContext>((sp, options) =>
                options.UseSqlite(sp.GetRequiredService<SqliteConnection>()));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _connection?.Dispose();
    }
}

public class UrlsControllerIntegrationTests : IDisposable
{
    private readonly UrlsControllerIntegrationTestsFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private HttpClient CreateClient() => _factory.CreateClient(
        new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });


    // --- POST /shorten ---

    [Fact]
    public async Task Request_WithUntrustedHostHeader_Returns400()
    {
        var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/shorten")
        {
            Content = JsonContent.Create(new { fullUrl = "https://example.com" })
        };
        request.Headers.Host = "evil.example";

        var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Post_Shorten_ValidRequest_Returns201WithShortUrl()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten", new
        {
            fullUrl = "https://example.com/some/path"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        // Assert the short URL against the alias actually minted for this request: a bare
        // Contains("/") would also pass for the full URL, so it would prove nothing.
        var body = await response.Content.ReadFromJsonAsync<ShortenUrlResponse>();
        body!.FullUrl.Should().Be("https://example.com/some/path");
        body.ShortUrl.Should().EndWith($"/{body.Alias}");
    }

    [Fact]
    public async Task Post_Shorten_WithCustomAlias_ReturnsAliasInResponse()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten", new
        {
            fullUrl = "https://example.com",
            customAlias = "my-alias"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        // Location is where the created resource now lives — the redirect route for the alias.
        response.Headers.Location!.ToString().Should().Be("/my-alias");

        var body = await response.Content.ReadFromJsonAsync<ShortenUrlResponse>();
        body!.Alias.Should().Be("my-alias");
    }

    [Fact]
    public async Task Post_Shorten_ResponseMatchesTheContractShape()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten",
            new { fullUrl = "https://example.com/very/long/path", customAlias = "my-alias" });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        // Read the raw JSON rather than deserialising into ShortenUrlResponse: web defaults are
        // case-insensitive and ignore unknown members, so the DTO cannot tell a renamed or leaked
        // field from a correct one. BeEquivalentTo fails on either, since it pins the set exactly.
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.EnumerateObject().Select(static p => p.Name)
            .Should().BeEquivalentTo("alias", "fullUrl", "shortUrl");

        // GetProperty is case-sensitive, so these also pin the contract's camelCase spelling.
        body.RootElement.GetProperty("alias").GetString().Should().Be("my-alias");
        body.RootElement.GetProperty("fullUrl").GetString().Should().Be("https://example.com/very/long/path");
        body.RootElement.GetProperty("shortUrl").GetString().Should().Be("http://localhost/my-alias");
    }

    [Fact]
    public async Task Post_Shorten_UppercaseCustomAlias_IsFoldedToLowercase()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten",
            new { fullUrl = "https://example.com", customAlias = "MyBrand" });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<ShortenUrlResponse>();
        body!.Alias.Should().Be("mybrand");
        response.Headers.Location!.ToString().Should().Be("/mybrand");

        var redirect = await client.GetAsync("/MYBRAND");
        redirect.StatusCode.Should().Be(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task Post_Shorten_PaddedCustomAlias_EchoesTheTrimmedAlias()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten",
            new { fullUrl = "https://example.com", customAlias = "  padded  " });

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var body = await response.Content.ReadFromJsonAsync<ShortenUrlResponse>();
        body!.Alias.Should().Be("padded");
        response.Headers.Location!.ToString().Should().Be("/padded");
    }

    [Fact]
    public async Task Post_Shorten_DuplicateAlias_Returns400()
    {
        var client = CreateClient();

        await client.PostAsJsonAsync("/shorten", new { fullUrl = "https://a.com", customAlias = "clash" });

        var response = await client.PostAsJsonAsync("/shorten", new { fullUrl = "https://b.com", customAlias = "clash" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Assert the envelope's message, not just the status: [ApiController] also produces
        // 400s, so the status alone wouldn't prove this came from the domain-error mapping.
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("error").GetString().Should().Contain("already taken");
    }

    [Theory]
    [InlineData("a")]           // below the 2-character minimum
    [InlineData("has spaces")]  // character outside the allowed set
    [InlineData("under_score")] // character outside the allowed set
    [InlineData("dots.here")]
    public async Task Post_Shorten_InvalidAlias_Returns400FromDomainMapping(string customAlias)
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten",
            new { fullUrl = "https://example.com", customAlias });

        await AssertRejectedAsInvalidAliasAsync(response);
    }

    [Fact]
    public async Task Post_Shorten_AliasLongerThan64Characters_Returns400FromDomainMapping()
    {
        var client = CreateClient();

        // Built rather than inlined: InlineData needs a compile-time constant, and counting 65
        // characters by eye in a string literal is a good way to write a 64-character test.
        var response = await client.PostAsJsonAsync("/shorten",
            new { fullUrl = "https://example.com", customAlias = new string('a', 65) });

        await AssertRejectedAsInvalidAliasAsync(response);
    }

    // Asserts the rejection is the InvalidAliasException mapping, not just any 400: [ApiController]
    // produces 400s too, and only GlobalExceptionMiddleware writes this { "error": ... } envelope.
    private static async Task AssertRejectedAsInvalidAliasAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("error").GetString()
            .Should().Contain("may only contain letters, numbers, and hyphens");
    }

    [Fact]
    public async Task Post_Shorten_NonAsciiAlias_Returns400FromDomainMapping()
    {
        var client = CreateClient();

        // Non-ASCII letters used to sail through validation, then fail while setting the Location
        // header: a 500 from the response, with the row already inserted.
        var response = await client.PostAsJsonAsync("/shorten",
            new { fullUrl = "https://example.com", customAlias = "naïve" });

        await AssertRejectedAsInvalidAliasAsync(response);
    }

    [Fact]
    public async Task Post_Shorten_ReservedAlias_Returns400FromDomainMapping()
    {
        var client = CreateClient();

        // "urls" used to be accepted (201), then GET /urls returned the list instead of a redirect,
        // so the created short link could never work.
        var response = await client.PostAsJsonAsync("/shorten",
            new { fullUrl = "https://example.com", customAlias = "urls" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("error").GetString().Should().Contain("reserved");
    }

    [Fact]
    public async Task Post_Shorten_MissingFullUrl_Returns400WithErrorEnvelope()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten", new { customAlias = "abc" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("error").GetString().Should().Be("fullUrl is required.");
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("ftp://example.com/file")]
    [InlineData("javascript:alert(1)")]
    [InlineData("http://")]
    public async Task Post_Shorten_InvalidOrUnsupportedUrl_Returns400(string fullUrl)
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten", new { fullUrl });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("error").GetString().Should().Be("fullUrl must be a valid URL.");
    }

    [Fact]
    public async Task Post_Shorten_UrlLongerThanMaxLength_Returns400WithTooLongMessage()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten",
            new { fullUrl = "https://example.com/" + new string('a', 2100) });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("error").GetString()
            .Should().Be("fullUrl must not exceed 2048 characters.");
    }

    [Fact]
    public async Task Post_Shorten_UrlThatGrowsPastMaxLengthWhenEncoded_Returns400WithTooLongMessage()
    {
        var client = CreateClient();
        // 2000 raw characters, but each 'é' becomes %C3%A9 (6 characters) in the stored form.
        var fullUrl = "https://example.com/" + new string('é', 1000);
        fullUrl.Length.Should().BeLessThan(HttpUrl.MaxLength);

        var response = await client.PostAsJsonAsync("/shorten", new { fullUrl });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("error").GetString()
            .Should().Be("fullUrl must not exceed 2048 characters.");
    }

    [Fact]
    public async Task Post_Shorten_NonAsciiUrl_IsStoredEncodedAndRedirects()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten",
            new { fullUrl = "https://münchen.example/café", customAlias = "cafe" });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<ShortenUrlResponse>();
        body!.FullUrl.Should().Be("https://xn--mnchen-3ya.example/caf%C3%A9");

        var redirect = await client.GetAsync("/cafe");
        redirect.StatusCode.Should().Be(HttpStatusCode.Redirect);
        // OriginalString keeps the wire form; ToString() decodes the escape back to Unicode.
        redirect.Headers.Location!.OriginalString
            .Should().Be("https://xn--mnchen-3ya.example/caf%C3%A9");
    }

    // --- GET /{alias} (redirect) ---

    [Fact]
    public async Task Get_Alias_ExistingAlias_Returns302WithLocation()
    {
        var client = CreateClient();
        await client.PostAsJsonAsync("/shorten", new { fullUrl = "https://target.com", customAlias = "redir" });

        var response = await client.GetAsync("/redir");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);

        // Trailing slash is ASP.NET's, not this API's: Redirect() runs the stored URL through
        // UrlHelper.Content, which normalises an absolute URL with no path to "…/".
        response.Headers.Location!.ToString().Should().Be("https://target.com/");
    }

    [Fact]
    public async Task Get_Alias_UnknownAlias_Returns404()
    {
        var client = CreateClient();

        var response = await client.GetAsync("/unknown-alias-xyz");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // --- GET /urls ---

    [Fact]
    public async Task Get_Urls_ReturnsAllShortenedUrls()
    {
        var client = CreateClient();
        await client.PostAsJsonAsync("/shorten", new { fullUrl = "https://one.com", customAlias = "list-one" });
        await client.PostAsJsonAsync("/shorten", new { fullUrl = "https://two.com", customAlias = "list-two" });

        var response = await client.GetAsync("/urls");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<UrlListPage>();
        body!.Items.Should().Contain(u => u.Alias == "list-one");
        body.Items.Should().Contain(u => u.Alias == "list-two");
        body.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task Get_Urls_ReturnsEntriesNewestFirst()
    {
        // Seeded through the database rather than POSTed: CreatedAt is stamped with DateTime.UtcNow,
        var now = DateTime.UtcNow;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ShortenedUrls.AddRange(
                new ShortenedUrl { Alias = "middle", FullUrl = "https://middle.com", CreatedAt = now.AddMinutes(-30) },
                new ShortenedUrl { Alias = "newest", FullUrl = "https://newest.com", CreatedAt = now },
                new ShortenedUrl { Alias = "oldest", FullUrl = "https://oldest.com", CreatedAt = now.AddMinutes(-60) });
            await db.SaveChangesAsync();
        }

        var client = CreateClient();
        var response = await client.GetAsync("/urls");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<UrlListPage>();
        body!.Items.Select(static u => u.Alias).Should().Equal("newest", "middle", "oldest");
        body.TotalPages.Should().Be(1);
    }

    [Fact]
    public async Task Get_Urls_ResponseMatchesTheContractShape()
    {
        var client = CreateClient();
        await client.PostAsJsonAsync("/shorten", new { fullUrl = "https://example.com", customAlias = "shape" });

        var response = await client.GetAsync("/urls");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        // Same reasoning as the POST shape test: assert the raw JSON, not a deserialised DTO.
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.EnumerateObject().Select(static p => p.Name)
            .Should().BeEquivalentTo("items", "page", "pageSize", "totalCount", "totalPages");
        body.RootElement.GetProperty("totalPages").GetInt32().Should().Be(1);

        var item = body.RootElement.GetProperty("items").EnumerateArray().Single();
        item.EnumerateObject().Select(static p => p.Name)
            .Should().BeEquivalentTo("alias", "fullUrl", "shortUrl");
        item.GetProperty("alias").GetString().Should().Be("shape");
        item.GetProperty("shortUrl").GetString().Should().Be("http://localhost/shape");
    }

    [Fact]
    public async Task Get_Urls_WhenNoneExist_ReturnsEmptyPage()
    {
        var client = CreateClient();

        var page = await client.GetFromJsonAsync<UrlListPage>("/urls");

        page!.Items.Should().BeEmpty();
        page.Page.Should().Be(1);
        page.TotalCount.Should().Be(0);
        page.TotalPages.Should().Be(0);
    }

    [Fact]
    public async Task Get_Urls_SecondPage_ReturnsTheSliceAfterTheConfiguredPageSize()
    {
        // Read the page size back from configuration instead of hardcoding it: that proves the
        // setting reaches the controller through IOptions, and the test survives the setting changing.
        var pageSize = _factory.Services.GetRequiredService<IOptions<PagingOptions>>().Value.PageSize;
        var now = DateTime.UtcNow;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ShortenedUrls.AddRange(Enumerable.Range(1, pageSize + 1).Select(i => new ShortenedUrl
            {
                Alias = $"page-{i}",
                FullUrl = $"https://example.com/{i}",
                CreatedAt = now.AddMinutes(-i)
            }));
            await db.SaveChangesAsync();
        }

        var client = CreateClient();
        var firstPage = await client.GetFromJsonAsync<UrlListPage>("/urls");
        var secondPage = await client.GetFromJsonAsync<UrlListPage>("/urls?page=2");
        var pageZero = await client.GetFromJsonAsync<UrlListPage>("/urls?page=0");

        firstPage!.Items.Should().HaveCount(pageSize);
        firstPage.Page.Should().Be(1);
        firstPage.TotalCount.Should().Be(pageSize + 1);
        firstPage.TotalPages.Should().Be(2);

        secondPage!.Items.Should().HaveCount(1);
        secondPage.Page.Should().Be(2);
        secondPage.TotalPages.Should().Be(2);

        // A page number below the first is answered with the first page, not a failure.
        pageZero!.Page.Should().Be(1);
        pageZero.Items.Should().HaveCount(pageSize);
    }

    [Fact]
    public async Task Get_Urls_NonNumericPage_Returns400WithErrorEnvelope()
    {
        var client = CreateClient();

        var response = await client.GetAsync("/urls?page=abc");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("error").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData(500_000_000)]   // (page - 1) * pageSize overflows int and used to wrap negative
    [InlineData(int.MaxValue)]
    public async Task Get_Urls_HugePageNumber_ReturnsEmptyPage(int page)
    {
        var client = CreateClient();
        await client.PostAsJsonAsync("/shorten", new { fullUrl = "https://example.com", customAlias = "huge-page" });

        var response = await client.GetAsync($"/urls?page={page}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<UrlListPage>();
        body!.Items.Should().BeEmpty();
        body.TotalCount.Should().Be(1);
        body.TotalPages.Should().Be(1);
    }

    // --- DELETE /{alias} ---

    [Fact]
    public async Task Delete_Alias_ExistingAlias_Returns204()
    {
        var client = CreateClient();
        await client.PostAsJsonAsync("/shorten", new { fullUrl = "https://example.com", customAlias = "del-me" });

        var response = await client.DeleteAsync("/del-me");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Delete_Alias_ThenGet_Returns404()
    {
        var client = CreateClient();
        await client.PostAsJsonAsync("/shorten", new { fullUrl = "https://example.com", customAlias = "gone" });

        await client.DeleteAsync("/gone");
        var getResponse = await client.GetAsync("/gone");

        getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_Alias_UnknownAlias_Returns404()
    {
        var client = CreateClient();

        var response = await client.DeleteAsync("/nobody");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_Alias_LeavesOtherAliasesInPlace()
    {
        var client = CreateClient();
        await client.PostAsJsonAsync("/shorten", new { fullUrl = "https://remove.com", customAlias = "remove-me" });
        await client.PostAsJsonAsync("/shorten", new { fullUrl = "https://keep.com", customAlias = "keep" });

        var response = await client.DeleteAsync("/remove-me");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var remaining = await client.GetFromJsonAsync<UrlListPage>("/urls");
        remaining!.Items.Select(static u => u.Alias).Should().Equal("keep");
        (await client.GetAsync("/keep")).StatusCode.Should().Be(HttpStatusCode.Redirect);
    }
}
