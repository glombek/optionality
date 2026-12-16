using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;

namespace Umbraco.Community.Optionality.EmptyValues;

/// <summary>
/// The owner a wrapped converter is given when it's asked what it gives for no value: an element with
/// the property's content type, but no properties and nothing published.
/// </summary>
internal sealed class NoValueElement(IPublishedContentType? contentType) : IPublishedElement
{
    public IPublishedContentType ContentType => contentType!;

    public Guid Key => Guid.Empty;

    public int Id => 0;

    public string Name => string.Empty;

    public int SortOrder => 0;

    public int CreatorId => 0;

    public DateTime CreateDate => DateTime.MinValue;

    public int WriterId => 0;

    public DateTime UpdateDate => DateTime.MinValue;

    public IReadOnlyDictionary<string, PublishedCultureInfo> Cultures { get; } = new Dictionary<string, PublishedCultureInfo>();

    public PublishedItemType ItemType => PublishedItemType.Element;

    public IEnumerable<IPublishedProperty> Properties => [];

    public IPublishedProperty? GetProperty(string alias) => null;

    public bool IsDraft(string? culture = null) => false;

    public bool IsPublished(string? culture = null) => false;
}
