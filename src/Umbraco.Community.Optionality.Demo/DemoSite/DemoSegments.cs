using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;

namespace Umbraco.Community.Optionality.Demo.DemoSite;

/// <summary>
/// Turns on segments for the demo, with two fixed segments, so Optionality properties can vary by
/// segment. Umbraco has no setting for this: a site (or a personalisation package) turns segments on
/// in code and provides its own <see cref="ISegmentService"/>.
/// </summary>
public class DemoSegmentsComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        // Shows "Allow vary by segment" on Document Types and properties in the backoffice.
        builder.Services.Configure<SegmentSettings>(settings => settings.Enabled = true);
        builder.Services.AddUnique<ISegmentService, DemoSegmentService>();
    }
}

/// <summary>The demo's segments, which the backoffice lists in the document workspace's variant picker.</summary>
public class DemoSegmentService : ISegmentService
{
    public static readonly Segment[] Segments =
    [
        new() { Alias = "members", Name = "Members" },
        new() { Alias = "campaign", Name = "Campaign" },
    ];

    // Only this method, so the demo builds on Umbraco 17, 18 and 19: in 17 and 18,
    // GetPagedSegmentsForDocumentAsync calls it, and 19 removed that one.
    public Task<Attempt<PagedModel<Segment>?, SegmentOperationStatus>> GetPagedSegmentsAsync(int skip = 0, int take = 100) =>
        Task.FromResult(Attempt.SucceedWithStatus<PagedModel<Segment>?, SegmentOperationStatus>(
            SegmentOperationStatus.Success,
            new PagedModel<Segment> { Total = Segments.Length, Items = Segments.Skip(skip).Take(take) }));
}
