using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace UrlShortener.Tests;

public class CorsConfigurationTests
{
    [Fact]
    public void Startup_WhenAllowedOriginsContainsWildcard_Throws()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting("AllowedOrigins:0", "*"));

        factory.Invoking(f => f.CreateClient())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*wildcard*");
    }

    [Fact]
    public void Startup_WhenAllowedOriginsIsEmpty_Throws()
    {
        // appsettings.json defines two origins; blank both so the filtered list is empty.
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("AllowedOrigins:0", "");
                builder.UseSetting("AllowedOrigins:1", "  ");
            });

        factory.Invoking(f => f.CreateClient())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*at least one origin*");
    }
}
