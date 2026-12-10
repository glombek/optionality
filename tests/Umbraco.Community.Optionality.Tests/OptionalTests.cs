using Umbraco.Cms.Core.Models;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

public class OptionalTests
{
    private static readonly Link Fallback = new() { Name = "Fallback" };

    [Fact]
    public void Coalescing_FallsBackOnlyWhenNotSet()
    {
        Optional<Link>? notSet = null;
        Optional<Link> setToNothing = new(null);
        Optional<Link> set = new(new Link { Name = "Override" });

        // Optional<Link> ?? Link is a Link, through the implicit conversion.
        Link? fromNotSet = notSet ?? Fallback;
        Link? fromSetToNothing = setToNothing ?? Fallback;
        Link? fromSet = set ?? Fallback;

        Assert.Same(Fallback, fromNotSet);
        Assert.Null(fromSetToNothing);
        Assert.Equal("Override", fromSet!.Name);
    }

    [Fact]
    public void ConvertsImplicitly_WithNotSetAsDefault()
    {
        Optional<DateTime>? notSet = null;
        DateTime fromNotSet = notSet;
        DateTime fromSet = new Optional<DateTime>(new DateTime(2026, 12, 10));
        string? fromSetToNothing = new Optional<string>(null);

        Assert.Equal(default, fromNotSet);
        Assert.Equal(new DateTime(2026, 12, 10), fromSet);
        Assert.Null(fromSetToNothing);
    }

    [Fact]
    public void Equality_ComparesValues()
    {
        Assert.Equal(new Optional<string>("a"), new Optional<string>("a"));
        Assert.NotEqual(new Optional<string>("a"), new Optional<string>("b"));
        Assert.Equal(new Optional<string>(null), new Optional<string>(null));
        Assert.NotEqual(new Optional<string>(null), new Optional<string>(""));
        Assert.True(new Optional<int>(1) == new Optional<int>(1));
        Assert.True(new Optional<int>(1) != new Optional<int>(2));
        Assert.Equal(new Optional<string>("a").GetHashCode(), new Optional<string>("a").GetHashCode());
    }

    [Fact]
    public void Equality_TellsSetToNothingFromNotSet()
    {
        Optional<string>? notSet = null;

        Assert.False(new Optional<string>(null) == notSet);
        Assert.True(new Optional<string>(null) != notSet);
        Assert.False(new Optional<string>(null).Equals(notSet));
        Assert.True(notSet == null);
    }

    [Fact]
    public void ToString_WritesTheValue()
    {
        Assert.Equal("hello", new Optional<string>("hello").ToString());
        Assert.Equal("42", new Optional<int>(42).ToString());
        Assert.Equal(string.Empty, new Optional<string>(null).ToString());
    }
}
