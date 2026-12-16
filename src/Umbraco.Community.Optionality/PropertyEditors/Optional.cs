using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Html;
using Umbraco.Cms.Core.Strings;

namespace Umbraco.Community.Optionality.PropertyEditors;

/// <summary>
/// An Optionality property value that's set, for wrapped types where <c>null</c> can't tell "not set"
/// apart from "set to nothing" (e.g. a Content Picker that's set, but to nothing). The property itself
/// is <c>null</c> when it isn't set; an <see cref="Optional{T}"/> means it's set, and its
/// <see cref="Value"/> may be <c>null</c> (set to nothing).
/// </summary>
/// <example>
/// It converts to <typeparamref name="T"/> implicitly, so <c>??</c> falls back only when the property isn't set:
/// <code>@(Model.LinkOverride ?? Model.Link)</code>
/// C# never applies this conversion to or from an interface (such as <c>IPublishedContent</c>), so use this instead:
/// <code>@(Model.PageOverride is { } o ? o.Value : Model.Page)</code>
/// </example>
public sealed class Optional<T> : IEquatable<Optional<T>>, IHtmlContent
{
    /// <summary>A value that's set, to <paramref name="value"/> (which may be <c>null</c>: set to nothing).</summary>
    public Optional(T? value) => Value = value;

    /// <summary>The value that's set, or <c>null</c> when it's set to nothing.</summary>
    public T? Value { get; }

    /// <summary>The value's text.</summary>
    public override string ToString() => Value?.ToString() ?? string.Empty;

    /// <summary>
    /// Makes <c>@Model.Property</c> write what the value would on its own: HTML (such as rich text) as
    /// it is, and anything else encoded.
    /// </summary>
    void IHtmlContent.WriteTo(TextWriter writer, HtmlEncoder encoder)
    {
        switch (Value)
        {
            case IHtmlEncodedString html:
                writer.Write(html.ToHtmlString());
                break;
            case IHtmlContent html:
                html.WriteTo(writer, encoder);
                break;
            default:
                encoder.Encode(writer, ToString());
                break;
        }
    }

    public bool Equals(Optional<T>? other) =>
        other is not null && EqualityComparer<T?>.Default.Equals(Value, other.Value);

    public override bool Equals(object? obj) => obj is Optional<T> other && Equals(other);

    public override int GetHashCode() => Value is null ? 0 : EqualityComparer<T?>.Default.GetHashCode(Value);

    public static bool operator ==(Optional<T>? left, Optional<T>? right) => left?.Equals(right) ?? right is null;

    public static bool operator !=(Optional<T>? left, Optional<T>? right) => !(left == right);

    /// <summary>
    /// The value, or <c>default</c> when it isn't set (<c>null</c>). This is what makes <c>??</c> work.
    /// Note that it also lets <c>Link? link = Model.LinkOverride;</c> compile, which turns "not set"
    /// into <c>null</c>, the same as "set to nothing".
    /// </summary>
    public static implicit operator T?(Optional<T>? optional) => optional is null ? default : optional.Value;
}
