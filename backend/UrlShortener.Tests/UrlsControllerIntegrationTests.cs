using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UrlShortener.Api.Data;
using UrlShortener.Api.Models;
using Xunit;

namespace UrlShortener.Tests;

public class UrlsControllerIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public UrlsControllerIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(
                    d => d.ServiceType == typeof(DbContextOptions<AppDbContext>));
                if (descriptor != null)
                    services.Remove(descriptor);

                var connection = new SqliteConnection("Data Source=:memory:");
                connection.Open();

                services.AddSingleton(connection);
                services.AddDbContext<AppDbContext>((sp, options) =>
                {
                    var sqliteConnection = sp.GetRequiredService<SqliteConnection>();
                    options.UseSqlite(sqliteConnection);
                });

                var serviceProvider = services.BuildServiceProvider();
                using var scope = serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                db.Database.EnsureCreated();
            });
        });
    }

    private HttpClient CreateClient() => _factory.CreateClient(
        new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    // Arranges a record that already exists in the database, so a test can exercise the
    // duplicate-alias path without depending on a preceding POST having succeeded.
    private async Task SeedExistingUrlAsync(string alias, string fullUrl)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ShortenedUrls.Add(new ShortenedUrl { Alias = alias, FullUrl = fullUrl });
        await db.SaveChangesAsync();
    }

    // --- POST /shorten ---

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
    public async Task Post_Shorten_DuplicateAlias_Returns400()
    {
        var client = CreateClient();
        await SeedExistingUrlAsync("clash", "https://existing.com");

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
    public async Task Post_Shorten_MissingFullUrl_Returns400()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten", new { customAlias = "abc" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Post_Shorten_InvalidUrl_Returns400()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync("/shorten", new { fullUrl = "not-a-url" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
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
        var body = await response.Content.ReadFromJsonAsync<List<UrlListItem>>();
        body!.Should().Contain(u => u.Alias == "list-one");
        body.Should().Contain(u => u.Alias == "list-two");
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
}
