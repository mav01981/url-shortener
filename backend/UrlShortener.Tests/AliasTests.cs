using FluentAssertions;
using UrlShortener.Api.Models;
using Xunit;

namespace UrlShortener.Tests;

public class AliasTests
{
    [Theory]
    [InlineData("  padded  ", "padded")]
    [InlineData("\ttabbed\n", "tabbed")]
    [InlineData("untouched", "untouched")]
    public void Normalize_TrimsSurroundingWhitespace(string raw, string expected)
    {
        Alias.Normalize(raw).Value.Should().Be(expected);
    }

    [Theory]
    [InlineData("ab")]                    // shortest accepted
    [InlineData("a-b")]
    [InlineData("ABC123")]
    public void IsWellFormed_AcceptsAliasesTheServiceStores(string value)
    {
        Alias.Normalize(value).IsWellFormed.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]                      // nothing to store
    [InlineData("   ")]                   // whitespace only
    [InlineData("a")]                     // below the minimum
    [InlineData("bad alias")]             // character outside the allowed set
    [InlineData("bad/alias")]
    [InlineData("café")]             // a letter, but not an ASCII one
    [InlineData("Тест")] // Cyrillic
    public void IsWellFormed_RejectsAliasesTheServiceWontStore(string value)
    {
        Alias.Normalize(value).IsWellFormed.Should().BeFalse();
    }

    [Fact]
    public void IsWellFormed_AcceptsAliasOfExactlyMaxLength()
    {
        Alias.Normalize(new string('a', Alias.MaxLength)).IsWellFormed.Should().BeTrue();
    }

    [Fact]
    public void IsWellFormed_RejectsAliasOneCharacterOverMaxLength()
    {
        Alias.Normalize(new string('a', Alias.MaxLength + 1)).IsWellFormed.Should().BeFalse();
    }

    [Theory]
    [InlineData("urls")]
    [InlineData("URLS")] // routing is case-insensitive, so this collides too
    [InlineData("shorten")]
    [InlineData("swagger")]
    public void IsReserved_TrueForRoutesTheAppServes(string value)
    {
        Alias.Normalize(value).IsReserved.Should().BeTrue();
    }

    [Theory]
    [InlineData("my-alias")]
    [InlineData("url")]
    [InlineData("shortens")]
    public void IsReserved_FalseForOrdinaryAliases(string value)
    {
        Alias.Normalize(value).IsReserved.Should().BeFalse();
    }

    [Fact]
    public void Generate_AlwaysProducesAWellFormedAlias()
    {
        Alias.Generate().IsWellFormed.Should().BeTrue();
    }
}
