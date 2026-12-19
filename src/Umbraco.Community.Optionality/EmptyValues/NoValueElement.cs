using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;

namespace Umbraco.Community.Optionality.EmptyValues;

/// <summary>
/// The owner a wrapped converter is given when it's asked what it gives for no value: an element with
/// the property's content type, but no properties and nothing published.
/// </summary>
// Virtual, so that when built against Umbraco 17 these still implement the members Umbraco 18 moved
// onto IPublishedElement from IPublishedContent.
internal class NoValueElement(IPublishedContentType? contentType) : IPublishedElement
{
    public virtual IPublishedContentType ContentType => contentType!;

    public virtual Guid Key => Guid.Empty;

    public virtual int Id => 0;

    public virtual string Name => string.Empty;

    public virtual int SortOrder => 0;

    public virtual int CreatorId => 0;

    public virtual DateTime CreateDate => DateTime.MinValue;

    public virtual int WriterId => 0;

    public virtual DateTime UpdateDate => DateTime.MinValue;

    public virtual IReadOnlyDictionary<string, PublishedCultureInfo> Cultures { get; } = new Dictionary<string, PublishedCultureInfo>();

    public virtual PublishedItemType ItemType => PublishedItemType.Element;

    public virtual IEnumerable<IPublishedProperty> Properties => [];

    public virtual IPublishedProperty? GetProperty(string alias) => null;

    public virtual bool IsDraft(string? culture = null) => false;

    public virtual bool IsPublished(string? culture = null) => false;
}
