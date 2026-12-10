using System.Text.Json;
using System.Text.Json.Nodes;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.Optionality.PropertyEditors;
using UmbracoConstants = Umbraco.Cms.Core.Constants;

namespace Umbraco.Community.Optionality.Demo.DemoSite;

/// <summary>
/// Creates the demo's schema and sample page on first run, so a fresh clone has something to try:
/// an "Optional …" Data Type wrapping each of the common built-in editors, an "Optionality Demo"
/// Document Type using them, its template, and a page with a mix of set, unset and empty values.
/// Anything that already exists is left alone, so edits made in the backoffice survive restarts, and
/// each piece (element type, Data Types, template) is looked up and reused, so a run that finds part
/// of the schema missing only creates the missing parts.
/// </summary>
public class DemoSiteSeeder(
    IRuntimeState runtimeState,
    IDataTypeService dataTypeService,
    IContentTypeService contentTypeService,
    IContentService contentService,
    ITemplateService templateService,
    ILanguageService languageService,
    PropertyEditorCollection propertyEditors,
    IConfigurationEditorJsonSerializer configurationSerializer,
    IShortStringHelper shortStringHelper,
    IWebHostEnvironment environment,
    ILogger<DemoSiteSeeder> logger)
    : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    public const string DocumentTypeAlias = "optionalityDemo";
    public const string VariantDocumentTypeAlias = "optionalityVariantDemo";
    public const string ArticleDocumentTypeAlias = "optionalityArticle";
    private const string SecondCulture = "da-DK";
    private const string BlockElementTypeAlias = "optionalityDemoBlock";
    private const string BlockListDataTypeName = "Optionality Demo Block List";

    /// <summary>The wrapped editors: property alias and name, and the built-in Data Type to wrap.</summary>
    private static readonly (string Alias, string Name, string InnerDataType)[] Properties =
    [
        ("optionalToggle", "Toggle", "True/false"),
        ("optionalTextstring", "Textstring", "Textstring"),
        ("optionalTextarea", "Textarea", "Textarea"),
        ("optionalInteger", "Integer", "Numeric"),
        ("optionalContentPicker", "Content Picker", "Content Picker"),
        ("optionalMediaPicker", "Media Picker", "Media Picker"),
        ("optionalMultiUrlPicker", "Multi URL Picker", "Multi URL Picker"),
        ("optionalRichText", "Rich Text", "Richtext editor"),
        ("optionalBlockList", "Block List", BlockListDataTypeName),
    ];

    /// <summary>An article's properties: what a real site might make optional, and why.</summary>
    private static readonly (string Alias, string Name, string InnerDataType, string Description)[] ArticleProperties =
    [
        ("headingOverride", "Heading override", "Textstring", "Shown instead of the page name when set."),
        ("metaDescription", "Meta description", "Textarea", "Inherited from the nearest ancestor when not set. Set it empty for no description."),
        ("hideFromSearch", "Hide from search engines", "True/false", "Inherited from the nearest ancestor when not set."),
        ("relatedCount", "Number of related pages", "Numeric", "3 when not set. Set it to 0 to show none."),
        ("featuredPage", "Featured page", "Content Picker", "Inherited from the nearest ancestor when not set. Set it with nothing picked to show none."),
        ("callsToAction", "Calls to action", "Multi URL Picker", "Inherited from the nearest ancestor when not set. Set it with no links to show none."),
        ("contentChecked", "Content checked", "True/false", "Yes or no once someone has checked it; not set until then."),
        ("readingTime", "Reading time (minutes)", "Numeric", "Not shown when not set. 0 means under a minute."),
    ];

    private static Guid User => UmbracoConstants.Security.SuperUserKey;

    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtimeState.Level != RuntimeLevel.Run)
        {
            return;
        }

        try
        {
            IContentType documentType = contentTypeService.Get(DocumentTypeAlias) ?? await CreateSchemaAsync();
            if (!contentService.GetRootContent().Any())
            {
                await CreateSamplePageAsync(documentType);
            }

            IContentType variantType = contentTypeService.Get(VariantDocumentTypeAlias) ?? await CreateVariantSchemaAsync(documentType);
            IContent? home = contentService.GetRootContent().FirstOrDefault(c => c.ContentType.Alias == DocumentTypeAlias);
            if (home is not null && contentService.Count(VariantDocumentTypeAlias) == 0)
            {
                await CreateVariantPageAsync(home, variantType);
            }

            IContentType articleType = contentTypeService.Get(ArticleDocumentTypeAlias) ?? await CreateArticleSchemaAsync(documentType);
            if (home is not null && contentService.Count(ArticleDocumentTypeAlias) == 0)
            {
                await CreateArticlePagesAsync(home, articleType);
            }
        }
        catch (Exception ex)
        {
            // The demo is a convenience; a seeding problem shouldn't stop the site starting.
            logger.LogError(ex, "Couldn't create the Optionality demo content");
        }
    }

    private async Task<IContentType> CreateSchemaAsync()
    {
        IDataType[] existing = (await dataTypeService.GetAllAsync()).ToArray();
        IContentType blockElement = contentTypeService.Get(BlockElementTypeAlias) ?? await CreateBlockElementTypeAsync(existing);
        IDataType blockList = await CreateBlockListDataTypeAsync(existing, blockElement);
        if (!existing.Any(d => d.Key == blockList.Key))
        {
            existing = [.. existing, blockList];
        }

        ITemplate template = await templateService.GetAsync(DocumentTypeAlias) ?? await CreateTemplateAsync("Optionality Demo", DocumentTypeAlias);

        var documentType = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = DocumentTypeAlias,
            Name = "Optionality Demo",
            Icon = "icon-checkbox",
            AllowedAsRoot = true,
            Description = "Each property wraps a built-in editor in Optionality.",
        };

        foreach ((string alias, string name, string innerName) in Properties)
        {
            IDataType inner = existing.FirstOrDefault(d => d.Name == innerName)
                ?? throw new InvalidOperationException($"The built-in '{innerName}' Data Type wasn't found.");
            string optionalName = $"Optional {innerName}";
            IDataType optional = existing.FirstOrDefault(d => d.Name == optionalName)
                ?? await CreateOptionalDataTypeAsync(optionalName, inner);
            documentType.AddPropertyType(
                new PropertyType(shortStringHelper, optional, alias) { Name = name, Description = $"Optionality wrapping \"{innerName}\"." },
                "content",
                "Content");
        }

        documentType.AllowedTemplates = [template];
        documentType.SetDefaultTemplate(template);
        Check(await contentTypeService.CreateAsync(documentType, User), "Document Type");
        logger.LogInformation("Created the Optionality demo Document Type");
        return documentType;
    }

    private async Task<IDataType> CreateOptionalDataTypeAsync(string name, IDataType inner)
    {
        var dataType = new DataType(propertyEditors[Constants.PropertyEditors.OptionalityAlias]!, configurationSerializer)
        {
            Name = name,
            EditorUiAlias = "Umbraco.Community.Optionality.PropertyEditorUi",
            ConfigurationData = new Dictionary<string, object> { ["innerDataTypeKey"] = inner.Key },
        };
        Check(await dataTypeService.CreateAsync(dataType, User), name);
        return dataType;
    }

    private async Task<IContentType> CreateBlockElementTypeAsync(IDataType[] existing)
    {
        var element = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = BlockElementTypeAlias,
            Name = "Optionality Demo Block",
            Icon = "icon-brick",
            IsElement = true,
        };
        element.AddPropertyType(
            new PropertyType(shortStringHelper, existing.First(d => d.Name == "Textstring"), "text") { Name = "Text" },
            "content",
            "Content");
        Check(await contentTypeService.CreateAsync(element, User), "block element type");
        return element;
    }

    private async Task<IDataType> CreateBlockListDataTypeAsync(IDataType[] existing, IContentType blockElement)
    {
        IDataType blockList = existing.FirstOrDefault(d => d.Name == BlockListDataTypeName)
            ?? new DataType(propertyEditors[UmbracoConstants.PropertyEditors.Aliases.BlockList]!, configurationSerializer)
            {
                Name = BlockListDataTypeName,
                EditorUiAlias = "Umb.PropertyEditorUi.BlockList",
                ConfigurationData = new Dictionary<string, object>
                {
                    ["blocks"] = new[] { new Dictionary<string, object> { ["contentElementTypeKey"] = blockElement.Key, ["label"] = "${ text }" } },
                },
            };
        if (blockList.HasIdentity)
        {
            return blockList;
        }

        Check(await dataTypeService.CreateAsync(blockList, User), BlockListDataTypeName);
        return blockList;
    }

    private async Task<ITemplate> CreateTemplateAsync(string name, string alias)
    {
        // The view is committed; creating the template from its own text keeps the file as it is.
        string viewPath = Path.Combine(environment.ContentRootPath, "Views", $"{alias}.cshtml");
        string content = System.IO.File.Exists(viewPath) ? await System.IO.File.ReadAllTextAsync(viewPath) : string.Empty;
        var result = await templateService.CreateAsync(name, alias, content, User);
        Check(result, "template");
        return result.Result!;
    }

    /// <summary>A page showing the cases Optionality exists for: set, not set, and set to an empty or false value.</summary>
    private async Task CreateSamplePageAsync(IContentType documentType)
    {
        // Saved envelopes record the wrapped Data Type, which Optionality needs to report references
        // (e.g. the content picker's, for "Used by"), so values set here record it too.
        var wrapped = new Dictionary<string, Guid>();
        foreach (IPropertyType propertyType in documentType.CompositionPropertyTypes)
        {
            if ((await dataTypeService.GetAsync(propertyType.DataTypeKey))?.ConfigurationObject is OptionalityConfiguration { InnerDataTypeKey: Guid innerKey })
            {
                wrapped[propertyType.Alias] = innerKey;
            }
        }

        void Set(IContent content, string alias, bool hasValue, object? value) =>
            content.SetValue(alias, Envelope(hasValue, value, wrapped.TryGetValue(alias, out Guid key) ? key : null));

        IContent page = contentService.Create("Optionality Demo", UmbracoConstants.System.Root, documentType);
        Guid blockKey = Guid.NewGuid();
        Guid elementKey = contentTypeService.Get(BlockElementTypeAlias)!.Key;

        // Set but false: the difference between "off" and "not answered".
        Set(page, "optionalToggle", true, false);
        // Set but empty: an explicit blank, rather than no value.
        Set(page, "optionalTextstring", true, string.Empty);
        // Not set: the inner value is kept, so ticking "Has value" again restores it, but it isn't output.
        Set(page, "optionalTextarea", false, "This text is kept but not shown, because Has value is off.");
        Set(page, "optionalInteger", true, 0);
        Set(page, "optionalMultiUrlPicker", true, new JsonArray(
            new JsonObject { ["name"] = "Umbraco", ["url"] = "https://umbraco.com", ["target"] = "_blank", ["type"] = "external" }));
        Set(page, "optionalRichText", true, new JsonObject { ["markup"] = "<p>Rich text with <strong>formatting</strong>.</p>", ["blocks"] = null });
        Set(page, "optionalBlockList", true, new JsonObject
        {
            ["layout"] = new JsonObject { [UmbracoConstants.PropertyEditors.Aliases.BlockList] = new JsonArray(new JsonObject { ["contentKey"] = blockKey }) },
            ["contentData"] = new JsonArray(new JsonObject
            {
                ["key"] = blockKey,
                ["contentTypeKey"] = elementKey,
                ["values"] = new JsonArray(new JsonObject { ["alias"] = "text", ["value"] = "A block inside an optional Block List" }),
            }),
            ["settingsData"] = new JsonArray(),
            ["expose"] = new JsonArray(new JsonObject { ["contentKey"] = blockKey, ["culture"] = null, ["segment"] = null }),
        });
        // The media picker is left unset: there's no media in a fresh install.

        contentService.Save(page);

        // Picks the page itself, so the content picker has something to show. Values set here are
        // stored as-is, so this is the UDI the Content Picker's value editor saves.
        Set(page, "optionalContentPicker", true, Udi.Create(UmbracoConstants.UdiEntityType.Document, page.Key).ToString());
        contentService.Save(page);
        contentService.Publish(page, ["*"]);
        logger.LogInformation("Created the Optionality demo page");
    }

    /// <summary>
    /// A culture-variant Document Type, allowed under the demo page, with Optionality properties that
    /// vary by culture and one that doesn't.
    /// </summary>
    private async Task<IContentType> CreateVariantSchemaAsync(IContentType parentType)
    {
        IDataType[] dataTypes = (await dataTypeService.GetAllAsync()).ToArray();
        IDataType Optional(string innerName) => dataTypes.First(d => d.Name == $"Optional {innerName}");

        ITemplate template = await templateService.GetAsync(VariantDocumentTypeAlias)
            ?? await CreateTemplateAsync("Optionality Variant Demo", VariantDocumentTypeAlias);
        var variantType = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = VariantDocumentTypeAlias,
            Name = "Optionality Variant Demo",
            Icon = "icon-globe",
            Variations = ContentVariation.Culture,
            Description = "Culture-variant Optionality properties.",
        };
        foreach ((string alias, string name, string inner, ContentVariation variations) in new[]
        {
            ("variantTextstring", "Textstring (varies by culture)", "Textstring", ContentVariation.Culture),
            ("variantToggle", "Toggle (varies by culture)", "True/false", ContentVariation.Culture),
            ("invariantTextstring", "Textstring (shared)", "Textstring", ContentVariation.Nothing),
        })
        {
            variantType.AddPropertyType(
                new PropertyType(shortStringHelper, Optional(inner), alias) { Name = name, Variations = variations },
                "content",
                "Content");
        }

        variantType.AllowedTemplates = [template];
        variantType.SetDefaultTemplate(template);
        Check(await contentTypeService.CreateAsync(variantType, User), "variant Document Type");

        // Let the variant page live under the demo page.
        IContentType parent = contentTypeService.Get(parentType.Key)!;
        parent.AllowedContentTypes = [.. parent.AllowedContentTypes ?? [], new ContentTypeSort(variantType.Key, 0, variantType.Alias)];
        Check(await contentTypeService.UpdateAsync(parent, User), "Document Type");
        logger.LogInformation("Created the Optionality variant demo Document Type");
        return variantType;
    }

    /// <summary>
    /// A second language and a culture-variant page under the demo page, with different Optionality
    /// values per culture: the "Has value" toggle and the value are both stored per culture.
    /// </summary>
    private async Task CreateVariantPageAsync(IContent home, IContentType variantType)
    {
        string defaultCulture = await languageService.GetDefaultIsoCodeAsync();
        if (await languageService.GetAsync(SecondCulture) is null)
        {
            var result = await languageService.CreateAsync(new Language(SecondCulture, "Danish"), User);
            if (!result.Success)
            {
                throw new InvalidOperationException($"Couldn't create the demo language: {result.Status}");
            }
        }

        IDataType[] dataTypes = (await dataTypeService.GetAllAsync()).ToArray();
        Guid? Wrapped(string innerName) =>
            (dataTypes.First(d => d.Name == $"Optional {innerName}").ConfigurationObject as OptionalityConfiguration)?.InnerDataTypeKey;
        Guid? textstring = Wrapped("Textstring");
        Guid? toggle = Wrapped("True/false");

        IContent page = contentService.Create("Variant demo", home.Id, variantType);
        page.SetCultureName("Variant demo", defaultCulture);
        page.SetCultureName("Variant-demo", SecondCulture);
        page.SetValue("variantTextstring", Envelope(true, "Set in the default language", textstring), defaultCulture);
        page.SetValue("variantTextstring", Envelope(false, "Kept, but not set in Danish", textstring), SecondCulture);
        page.SetValue("variantToggle", Envelope(false, null, toggle), defaultCulture);
        page.SetValue("variantToggle", Envelope(true, 1, toggle), SecondCulture);
        page.SetValue("invariantTextstring", Envelope(true, "The same in every language", textstring));
        contentService.Save(page);
        contentService.Publish(page, ["*"]);
        logger.LogInformation("Created the Optionality variant demo page");
    }

    /// <summary>
    /// An article Document Type, allowed under the demo page and under itself, whose properties are
    /// overrides of a default, or of the same property on an ancestor.
    /// </summary>
    private async Task<IContentType> CreateArticleSchemaAsync(IContentType parentType)
    {
        IDataType[] dataTypes = (await dataTypeService.GetAllAsync()).ToArray();
        ITemplate template = await templateService.GetAsync(ArticleDocumentTypeAlias)
            ?? await CreateTemplateAsync("Optionality Article", ArticleDocumentTypeAlias);
        var articleType = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = ArticleDocumentTypeAlias,
            Name = "Optionality Article",
            Icon = "icon-article",
            Description = "Real-world Optionality properties: overrides, and values inherited from ancestors.",
        };
        foreach ((string alias, string name, string inner, string description) in ArticleProperties)
        {
            articleType.AddPropertyType(
                new PropertyType(shortStringHelper, dataTypes.First(d => d.Name == $"Optional {inner}"), alias) { Name = name, Description = description },
                "content",
                "Content");
        }

        articleType.AllowedTemplates = [template];
        articleType.SetDefaultTemplate(template);
        Check(await contentTypeService.CreateAsync(articleType, User), "article Document Type");

        articleType.AllowedContentTypes = [new ContentTypeSort(articleType.Key, 0, articleType.Alias)];
        Check(await contentTypeService.UpdateAsync(articleType, User), "article Document Type");
        IContentType parent = contentTypeService.Get(parentType.Key)!;
        parent.AllowedContentTypes = [.. parent.AllowedContentTypes ?? [], new ContentTypeSort(articleType.Key, 1, articleType.Alias)];
        Check(await contentTypeService.UpdateAsync(parent, User), "Document Type");
        logger.LogInformation("Created the Optionality article Document Type");
        return articleType;
    }

    /// <summary>
    /// A "Guides" section that sets defaults for its articles, and articles under it that inherit,
    /// override, or set a value to nothing.
    /// </summary>
    private async Task CreateArticlePagesAsync(IContent home, IContentType articleType)
    {
        IDataType[] dataTypes = (await dataTypeService.GetAllAsync()).ToArray();
        Dictionary<string, Guid?> wrapped = ArticleProperties.ToDictionary(
            p => p.Alias,
            p => (dataTypes.First(d => d.Name == $"Optional {p.InnerDataType}").ConfigurationObject as OptionalityConfiguration)?.InnerDataTypeKey);

        void Set(IContent content, string alias, object? value) => content.SetValue(alias, Envelope(true, value, wrapped[alias]));

        static JsonArray Links(params (string Name, string Url)[] links) =>
            new([.. links.Select(l => (JsonNode)new JsonObject { ["name"] = l.Name, ["url"] = l.Url, ["type"] = "external" })]);

        IContent Publish(IContent content)
        {
            contentService.Save(content);
            contentService.Publish(content, ["*"]);
            return content;
        }

        IContent guides = contentService.Create("Guides", home.Id, articleType);
        Set(guides, "metaDescription", "Guides to editing the site.");
        Set(guides, "hideFromSearch", true);
        Set(guides, "featuredPage", Udi.Create(UmbracoConstants.UdiEntityType.Document, home.Key).ToString());
        Set(guides, "callsToAction", Links(("Contact the web team", "https://example.com/contact")));
        Set(guides, "contentChecked", true);
        Publish(guides);

        // Overrides every inherited value, including with "nothing".
        IContent writing = contentService.Create("Writing a guide", guides.Id, articleType);
        Set(writing, "headingOverride", "How to write a guide");
        Set(writing, "metaDescription", string.Empty);
        Set(writing, "hideFromSearch", false);
        Set(writing, "relatedCount", 0);
        Set(writing, "featuredPage", null);
        Set(writing, "callsToAction", new JsonArray());
        Set(writing, "contentChecked", false);
        Set(writing, "readingTime", 0);
        Publish(writing);

        // Overrides some values and inherits the rest.
        IContent publishing = contentService.Create("Publishing a guide", guides.Id, articleType);
        Set(publishing, "relatedCount", 1);
        Set(publishing, "readingTime", 4);
        Set(publishing, "callsToAction", Links(("Publishing checklist", "https://example.com/checklist"), ("Ask for a review", "https://example.com/review")));
        Publish(publishing);

        // Sets nothing, so everything comes from Guides or the defaults.
        Publish(contentService.Create("Inheriting everything", guides.Id, articleType));
        logger.LogInformation("Created the Optionality article pages");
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
