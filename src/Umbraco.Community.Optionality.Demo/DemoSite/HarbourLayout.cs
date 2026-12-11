using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Strings;

namespace Umbraco.Community.Optionality.Demo.DemoSite;

/// <summary>What the example site's layout shows, once a page's overrides have been applied to the site's settings.</summary>
public record HarbourLayout(
    IPublishedContent Page,
    IPublishedContent Site,
    string Title,
    IHtmlEncodedString? Banner,
    Link? HeaderButton,
    int DeliveryCharge,
    IHtmlEncodedString? Body,
    IReadOnlyList<HarbourOverride> Overrides);

/// <summary>One of the site's settings on a page: the site's value, the page's override and the result.</summary>
public record HarbourOverride(string Setting, string Site, string ThisPage, string Result);
