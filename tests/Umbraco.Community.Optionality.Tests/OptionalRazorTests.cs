using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.Rendering;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Web.Common.Views;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>What a view writes for an <see cref="Optional{T}"/>, with Umbraco's own view page.</summary>
public class OptionalRazorTests
{
    private const string Html = "<p>Fish &amp; chips</p>";
    private const string Script = "<script>alert(\"x\")</script>";
    private const string EncodedScript = "&lt;script&gt;alert(&quot;x&quot;)&lt;/script&gt;";

    private sealed class Page : UmbracoViewPage<object>
    {
        public Page() => HtmlEncoder = HtmlEncoder.Default;

        // Umbraco's setter needs a running site.
        public override ViewContext ViewContext { get; set; } = new() { Writer = new StringWriter() };

        public string Written => ViewContext.Writer.ToString()!;

        public override Task ExecuteAsync() => Task.CompletedTask;
    }

    /// <summary><c>@value</c></summary>
    private static string Write(object? value)
    {
        var page = new Page();
        page.Write(value);
        return page.Written;
    }

    /// <summary><c>&lt;a title="@value"&gt;</c>, as Razor compiles it.</summary>
    private static string WriteAttribute(object? value)
    {
        var page = new Page();
        page.BeginWriteAttribute("title", " title=\"", 0, "\"", 0, 1);
        page.WriteAttributeValue(string.Empty, 0, value, 0, 0, false);
        page.EndWriteAttribute();
        return page.Written;
    }

    [Fact]
    public void RichText_IsWrittenAsHtml()
    {
        Assert.Equal(Html, Write(new Optional<IHtmlEncodedString>(new HtmlEncodedString(Html))));
        Assert.Equal(Html, Write(new Optional<HtmlEncodedString>(new HtmlEncodedString(Html))));
    }

    [Fact]
    public void HtmlContent_IsWrittenAsHtml()
    {
        Assert.Equal(Html, Write(new Optional<IHtmlContent>(new HtmlString(Html))));

        var tag = new TagBuilder("b");
        tag.InnerHtml.Append("<");
        Assert.Equal("<b>&lt;</b>", Write(new Optional<TagBuilder>(tag)));
    }

    [Fact]
    public void AnObjectHoldingHtml_IsWrittenAsHtml_AsItIsOnItsOwn()
    {
        Assert.Equal(Html, Write(new Optional<object>(new HtmlEncodedString(Html))));
    }

    private sealed record Named(string Name)
    {
        public override string ToString() => Name;
    }

    [Fact]
    public void EverythingElse_IsEncoded()
    {
        Assert.Equal(EncodedScript, Write(new Optional<string>(Script)));
        Assert.Equal(EncodedScript, Write(new Optional<object>(Script)));
        Assert.Equal(EncodedScript, Write(new Optional<Named>(new Named(Script))));
        Assert.Equal("42", Write(new Optional<int>(42)));
    }

    [Fact]
    public void Nothing_IsWrittenForNull()
    {
        Assert.Empty(Write(null));
        Assert.Empty(Write(new Optional<string>(null)));
        Assert.Empty(Write(new Optional<IHtmlEncodedString>(null)));
        Assert.Empty(Write(new Optional<IHtmlContent>(null)));
        Assert.Empty(Write(new Optional<HtmlEncodedString>(new HtmlEncodedString(null!))));
    }

    [Fact]
    public void InAnAttribute_AValueIsWrittenAsItIsOnItsOwn()
    {
        Assert.Equal($" title=\"{EncodedScript}\"", WriteAttribute(new Optional<string>(Script)));
        Assert.Equal(" title=\"\"", WriteAttribute(new Optional<string>(null)));
        Assert.Empty(WriteAttribute(null));

        var richText = new HtmlEncodedString(Html);
        Assert.Equal(WriteAttribute(richText), WriteAttribute(new Optional<IHtmlEncodedString>(richText)));
    }

    [Fact]
    public void InAString_AValueIsItsText()
    {
        var text = new Optional<string>(Script);
        var richText = new Optional<IHtmlEncodedString>(new HtmlEncodedString(Html));

        Assert.Equal($"a{Script}b", "a" + text + "b");
        Assert.Equal($"a{Html}b", $"a{richText}b");

        // Once it's a string, it's encoded like any other.
        Assert.Equal("a&lt;p&gt;Fish &amp;amp; chips&lt;/p&gt;", Write("a" + richText));
    }
}
