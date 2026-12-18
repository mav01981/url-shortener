using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace UrlShortener.Tests;

public class AllowedHostsTests
{
    [Fact]
    public void Startup_WhenAllowedHostsContainsWildcard_Throws()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting("AllowedHosts", "*"));

        factory.Invoking(f => f.CreateClient())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*wildcard*");
    }

    [Fact]
    public void Startup_WhenAllowedHostsIsEmpty_Throws()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting("AllowedHosts", " ; "));

        factory.Invoking(f => f.CreateClient())
            .Should().Throw<InvalidOperationException>()
            .WithMessage("*at least one host*");
    }
}
