using System.Text.Json;
using System.Text.Json.Nodes;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.Optionality.PropertyEditors;
using UmbracoConstants = Umbraco.Cms.Core.Constants;

namespace Umbraco.Community.Optionality.Demo.DemoSite;

/// <summary>
/// A segment-variant Document Type, allowed under the demo page, and a page with different Optionality
/// values per segment (see <see cref="DemoSegmentService"/>). Runs after <see cref="DemoSiteSeeder"/>,
/// whose Optional Textstring and Optional True/false Data Types it uses, and only creates what's missing.
/// </summary>
public class SegmentDemoSeeder(
    IRuntimeState runtimeState,
    IDataTypeService dataTypeService,
    IContentTypeService contentTypeService,
    IContentService contentService,
    ITemplateService templateService,
    IShortStringHelper shortStringHelper,
    IWebHostEnvironment environment,
    ILogger<SegmentDemoSeeder> logger)
    : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    public const string DocumentTypeAlias = "optionalitySegmentDemo";

    /// <summary>The properties: alias, name, the Data Type to wrap, and how they vary.</summary>
    private static readonly (string Alias, string Name, string InnerDataType, ContentVariation Variations)[] Properties =
    [
        ("segmentTextstring", "Textstring (varies by segment)", "Textstring", ContentVariation.Segment),
        ("segmentStrapline", "Strapline (varies by segment)", "Textstring", ContentVariation.Segment),
        ("segmentToggle", "Toggle (varies by segment)", "True/false", ContentVariation.Segment),
        ("invariantTextstring", "Textstring (shared)", "Textstring", ContentVariation.Nothing),
    ];

    private static Guid User => UmbracoConstants.Security.SuperUserKey;

    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtimeState.Level != RuntimeLevel.Run || contentTypeService.Get(DemoSiteSeeder.DocumentTypeAlias) is not { } parentType)
        {
            return;
        }

        try
        {
            IContentType segmentType = contentTypeService.Get(DocumentTypeAlias) ?? await CreateSchemaAsync();
            await AllowUnderDemoPageAsync(parentType, segmentType);
            IContent? home = contentService.GetRootContent().FirstOrDefault(c => c.ContentType.Alias == DemoSiteSeeder.DocumentTypeAlias);
            if (home is not null && contentService.Count(DocumentTypeAlias) == 0)
            {
                await CreatePageAsync(home, segmentType);
            }
        }
        catch (Exception ex)
        {
            // The demo is a convenience; a seeding problem shouldn't stop the site starting.
            logger.LogError(ex, "Couldn't create the Optionality segment demo");
        }
    }

    private async Task<IContentType> CreateSchemaAsync()
    {
        IDataType[] dataTypes = (await dataTypeService.GetAllAsync()).ToArray();
        ITemplate template = await templateService.GetAsync(DocumentTypeAlias) ?? await CreateTemplateAsync("Optionality Segment Demo");
        var segmentType = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = DocumentTypeAlias,
            Name = "Optionality Segment Demo",
            Icon = "icon-users",
            Variations = ContentVariation.Segment,
            Description = "Segment-variant Optionality properties.",
        };
        foreach ((string alias, string name, string inner, ContentVariation variations) in Properties)
        {
            segmentType.AddPropertyType(
                new PropertyType(shortStringHelper, dataTypes.First(d => d.Name == $"Optional {inner}"), alias) { Name = name, Variations = variations },
                "content",
                "Content");
        }

        segmentType.AllowedTemplates = [template];
        segmentType.SetDefaultTemplate(template);
        Check(await contentTypeService.CreateAsync(segmentType, User), "segment Document Type");
        logger.LogInformation("Created the Optionality segment demo Document Type");
        return segmentType;
    }

    /// <summary>
    /// Lets the segment page live under the demo page. Checked on every start, not only when the
    /// Document Type is created, so it's still added if that start failed after creating it.
    /// </summary>
    private async Task AllowUnderDemoPageAsync(IContentType parentType, IContentType segmentType)
    {
        if (parentType.AllowedContentTypes?.Any(t => t.Key == segmentType.Key) == true)
        {
            return;
        }

        IContentType parent = contentTypeService.Get(parentType.Key)!;
        int sortOrder = parent.AllowedContentTypes?.Select(t => t.SortOrder + 1).DefaultIfEmpty(0).Max() ?? 0;
        parent.AllowedContentTypes = [.. parent.AllowedContentTypes ?? [], new ContentTypeSort(segmentType.Key, sortOrder, segmentType.Alias)];
        Check(await contentTypeService.UpdateAsync(parent, User), "Document Type");
        logger.LogInformation("Allowed the Optionality segment demo page under the demo page");
    }

    /// <summary>
    /// A page whose values differ between the default segment and the demo's segments: set, not set
    /// (which falls back to the default segment's value), and set to nothing (which doesn't).
    /// </summary>
    private async Task CreatePageAsync(IContent home, IContentType segmentType)
    {
        IDataType[] dataTypes = (await dataTypeService.GetAllAsync()).ToArray();
        Guid? Wrapped(string innerName) =>
            (dataTypes.First(d => d.Name == $"Optional {innerName}").ConfigurationObject as OptionalityConfiguration)?.InnerDataTypeKey;
        Guid? textstring = Wrapped("Textstring");
        Guid? toggle = Wrapped("True/false");

        IContent page = contentService.Create("Segment demo", home.Id, segmentType);

        // Set in the default segment and for members; not set for the campaign, whose value is kept but not output.
        page.SetValue("segmentTextstring", Envelope(true, "Set in the default segment", textstring));
        page.SetValue("segmentTextstring", Envelope(true, "Set for members", textstring), segment: "members");
        page.SetValue("segmentTextstring", Envelope(false, "Kept, but not set for the campaign", textstring), segment: "campaign");

        // Set to nothing for members, which blanks it; nothing saved for the campaign.
        page.SetValue("segmentStrapline", Envelope(true, "Fresh coffee, every day", textstring));
        page.SetValue("segmentStrapline", Envelope(true, string.Empty, textstring), segment: "members");

        // Not set in the default segment, true for members and false for the campaign.
        page.SetValue("segmentToggle", Envelope(false, null, toggle));
        page.SetValue("segmentToggle", Envelope(true, 1, toggle), segment: "members");
        page.SetValue("segmentToggle", Envelope(true, 0, toggle), segment: "campaign");

        page.SetValue("invariantTextstring", Envelope(true, "The same in every segment", textstring));
        contentService.Save(page);
        contentService.Publish(page, ["*"]);
        logger.LogInformation("Created the Optionality segment demo page");
    }

    private async Task<ITemplate> CreateTemplateAsync(string name)
    {
        // The view is committed; creating the template from its own text keeps the file as it is.
        string viewPath = Path.Combine(environment.ContentRootPath, "Views", $"{DocumentTypeAlias}.cshtml");
        string content = System.IO.File.Exists(viewPath) ? await System.IO.File.ReadAllTextAsync(viewPath) : string.Empty;
        var result = await templateService.CreateAsync(name, DocumentTypeAlias, content, User);
        Check(result, "template");
        return result.Result!;
    }

    private static string Envelope(bool hasValue, object? value, Guid? innerDataTypeKey)
    {
        var envelope = new JsonObject { ["hasValue"] = hasValue, ["value"] = JsonSerializer.SerializeToNode(value) };
        if (innerDataTypeKey is Guid key)
        {
            envelope["dataType"] = key;
        }

        return envelope.ToJsonString();
    }

    private static void Check<TStatus>(Attempt<TStatus> result, string what)
    {
        if (!result.Success)
        {
            throw new InvalidOperationException($"Couldn't create the demo {what}: {result.Result}");
        }
    }

    private static void Check<TResult, TStatus>(Attempt<TResult, TStatus> result, string what)
    {
        if (!result.Success)
        {
            throw new InvalidOperationException($"Couldn't create the demo {what}: {result.Status}");
        }
    }
}
