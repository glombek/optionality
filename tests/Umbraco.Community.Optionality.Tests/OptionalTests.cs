using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

public class OptionalTests
{
    [Fact]
    public void None_HasNoValue()
    {
        Assert.False(Optional<string>.None.HasValue);
        Assert.Null(Optional<string>.None.Value);
    }

    [Fact]
    public void Some_KeepsAnEmptyValueAsSet()
    {
        Optional<string> empty = Optional<string>.Some(string.Empty);

        Assert.True(empty.HasValue);
        Assert.Equal(string.Empty, empty.Value);
    }

    [Fact]
    public void GetValueOrDefault_UsesTheFallbackOnlyWhenNotSet()
    {
        Assert.Equal("fallback", Optional<string>.None.GetValueOrDefault("fallback"));
        Assert.Equal(string.Empty, Optional<string>.Some(string.Empty).GetValueOrDefault("fallback"));
        Assert.False(Optional<bool>.Some(false).GetValueOrDefault(true));
        Assert.True(Optional<bool>.None.GetValueOrDefault(true));
        Assert.Equal(0, Optional<int>.None.GetValueOrDefault());
    }

    [Fact]
    public void TryGetValue_ReportsWhetherItsSet()
    {
        Assert.True(Optional<int>.Some(0).TryGetValue(out int zero));
        Assert.Equal(0, zero);
        Assert.False(Optional<int>.None.TryGetValue(out _));
    }

    [Fact]
    public void TryGetValue_IsTrueForAValueSetToNull()
    {
        Assert.True(Optional<string?>.Some(null).TryGetValue(out string? value));
        Assert.Null(value);
    }

    [Fact]
    public void GetValueOrDefault_KeepsAValueSetToNull()
    {
        Assert.Null(Optional<string?>.Some(null).GetValueOrDefault("fallback"));
    }

    [Fact]
    public void Constructor_IgnoresTheValueWhenNotSet()
    {
        Optional<int> notSet = new(false, 7);

        Assert.False(notSet.HasValue);
        Assert.Equal(0, notSet.Value);
        Assert.Equal(0, (int)notSet);
        Assert.Equal(Optional<int>.None.GetHashCode(), notSet.GetHashCode());
    }

    [Fact]
    public void Map_TransformsOnlyASetValue()
    {
        Assert.Equal(Optional<int>.Some(5), Optional<string>.Some("hello").Map(s => s.Length));
        Assert.Equal(Optional<int>.None, Optional<string>.None.Map(s => s.Length));
    }

    [Fact]
    public void Map_CallsTheMapWithNullForAValueSetToNull()
    {
        string? seen = "not called";

        Optional<int> mapped = Optional<string?>.Some(null).Map(s =>
        {
            seen = s;
            return s?.Length ?? -1;
        });

        Assert.Null(seen);
        Assert.Equal(Optional<int>.Some(-1), mapped);
    }

    [Fact]
    public void ToString_IsTheValueOrNothing()
    {
        Assert.Equal("42", Optional<int>.Some(42).ToString());
        Assert.Equal("False", Optional<bool>.Some(false).ToString());
        Assert.Equal(string.Empty, Optional<int>.None.ToString());
        Assert.Equal(string.Empty, Optional<string?>.Some(null).ToString());
    }

    [Fact]
    public void Equality_ComparesHasValueAndValue()
    {
        Assert.Equal(Optional<string>.Some("a"), Optional<string>.Some("a"));
        Assert.NotEqual(Optional<string>.Some("a"), Optional<string>.Some("b"));
        Assert.NotEqual(Optional<string?>.Some(null), Optional<string?>.None);
        Assert.True(Optional<int>.None == new Optional<int>(false, 7));
    }

    [Fact]
    public void ExplicitConversion_GivesTheValue()
    {
        Assert.Equal("a", (string?)Optional<string>.Some("a"));
        Assert.Null((string?)Optional<string>.None);
    }
}
