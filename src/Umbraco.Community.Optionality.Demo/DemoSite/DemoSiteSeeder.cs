using System.Text.Json;
using System.Text.Json.Nodes;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.IO;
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
/// Creates the demo's Data Types, Document Type, template and sample page, reusing any that exist.
/// On later starts it adds missing demo properties and fills never-set pickers, republishing the
/// page only if it had no pending changes.
/// </summary>
public class DemoSiteSeeder(
    IRuntimeState runtimeState,
    IDataTypeService dataTypeService,
    IContentTypeService contentTypeService,
    IContentService contentService,
    IMediaService mediaService,
    MediaFileManager mediaFileManager,
    MediaUrlGeneratorCollection mediaUrlGenerators,
    IContentTypeBaseServiceProvider contentTypeBaseServiceProvider,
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
    public const string SiteHomeDocumentTypeAlias = "harbourHome";
    public const string SitePageDocumentTypeAlias = "harbourPage";
    public const string BlocksDocumentTypeAlias = "optionalityBlocksDemo";
    private const string SecondCulture = "da-DK";
    private const string BlockElementTypeAlias = "optionalityDemoBlock";
    private const string BlockListDataTypeName = "Optionality Demo Block List";
    private const string SingleLinkDataTypeName = "Single Link";
    private const string QuoteElementTypeAlias = "optionalityDemoQuote";
    private const string NestedElementTypeAlias = "optionalityDemoNested";
    private const string NestedBlockListDataTypeName = "Optionality Demo Block List (nested)";
    private const string CalloutElementTypeAlias = "optionalityDemoCallout";
    private const string RichTextBlocksDataTypeName = "Optionality Demo Rich Text with blocks";
    private const string RichTextBlocksAlias = "richTextWithBlocks";
    private const string SectionElementTypeAlias = "optionalityDemoSection";
    private static readonly Guid SectionAreaKey = new("4f1d7c0e-8a35-4c55-9a8e-2b6f0d3c9e71");

    /// <summary>
    /// The blocks pages besides "Blocks demo", one for each other state of the wrapped editors: their key,
    /// which finds them however they're renamed, name, and whether they're set.
    /// </summary>
    private static readonly (Guid Key, string Name, bool HasValue)[] BlocksStatePages =
    [
        (new("0c8f6a52-3d1e-4b7a-9f20-5e6d1c4b8a01"), "Blocks demo: set to nothing", true),
        (new("0c8f6a52-3d1e-4b7a-9f20-5e6d1c4b8a02"), "Blocks demo: not set", false),
    ];
    private const string TreepickerDataTypeName = "Multinode Treepicker";
    private const string SingleNodeTreepickerDataTypeName = "Single Node Treepicker";

    /// <summary>The demo's images, from <c>DemoSite/Media</c>: media name and file.</summary>
    private static readonly (string Name, string File)[] DemoImages =
    [
        ("Harbour", "harbour.jpg"),
        ("Coffee", "coffee.jpg"),
    ];

    /// <summary>The wrapped editors: property alias and name, and the built-in Data Type to wrap.</summary>
    private static readonly (string Alias, string Name, string InnerDataType)[] Properties =
    [
        ("optionalToggle", "Toggle", "True/false"),
        ("optionalTextstring", "Textstring", "Textstring"),
        ("optionalTextarea", "Textarea", "Textarea"),
        ("optionalInteger", "Integer", "Numeric"),
        ("optionalContentPicker", "Content Picker", "Content Picker"),
        ("optionalMediaPicker", "Media Picker", "Media Picker"),
        ("optionalMultipleMediaPicker", "Multiple Media Picker", "Multiple Media Picker"),
        ("optionalMultiUrlPicker", "Multi URL Picker", "Multi URL Picker"),
        ("optionalSingleLink", "Single Link", SingleLinkDataTypeName),
        ("optionalMultinodeTreepicker", "Multinode Treepicker", TreepickerDataTypeName),
        ("optionalSingleNodeTreepicker", "Single Node Treepicker", SingleNodeTreepickerDataTypeName),
        ("optionalRichText", "Rich Text", "Richtext editor"),
        ("optionalBlockList", "Block List", BlockListDataTypeName),
    ];

    /// <summary>
    /// The example site's settings: plain properties on its home page, each of which a page can
    /// override with an Optionality property, even with an empty value.
    /// </summary>
    private static readonly (string Alias, string Name, string DataType, string Description)[] SiteSettings =
    [
        ("titleSuffix", "Title suffix", "Textstring", "Added to the end of every page's title."),
        ("banner", "Announcement banner", "Richtext editor", "Shown at the top of every page."),
        ("headerButton", "Header button", SingleLinkDataTypeName, "Shown in every page's header."),
        ("deliveryCharge", "Delivery charge (£)", "Numeric", "Charged on every order."),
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
            IContentType documentType = contentTypeService.Get(DocumentTypeAlias) is { } existingType
                ? await AddMissingPropertiesAsync(existingType)
                : await CreateSchemaAsync();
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

            IContentType? siteHomeType = contentTypeService.Get(SiteHomeDocumentTypeAlias);
            IContentType? sitePageType = contentTypeService.Get(SitePageDocumentTypeAlias);
            if (siteHomeType is null || sitePageType is null)
            {
                (siteHomeType, sitePageType) = await CreateSiteSchemaAsync(documentType);
            }

            if (home is not null && contentService.Count(SiteHomeDocumentTypeAlias) == 0)
            {
                await CreateSitePagesAsync(home, siteHomeType, sitePageType);
            }

            IContentType blocksType = contentTypeService.Get(BlocksDocumentTypeAlias) ?? await CreateBlocksSchemaAsync(documentType);
            if (home is not null && contentService.Count(BlocksDocumentTypeAlias) == 0)
            {
                await CreateBlocksPageAsync(home, blocksType);
            }

            if (home is not null)
            {
                await SetPickerExamplesAsync(home);
            }
        }
        catch (Exception ex)
        {
            // The demo is a convenience; a seeding problem shouldn't stop the site starting.
            logger.LogError(ex, "Couldn't create the Optionality demo content");
        }

        // Last, and on its own, so a problem here doesn't stop the rest of the demo being created.
        try
        {
            if (contentTypeService.Get(BlocksDocumentTypeAlias) is { } blocksType)
            {
                await AddRichTextBlocksAsync(blocksType);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Couldn't add Rich Text with blocks to the Optionality blocks demo");
        }

        try
        {
            if (contentTypeService.Get(BlocksDocumentTypeAlias) is { } blocksType)
            {
                await AddGridSectionAsync(blocksType);
                await CreateBlocksStatePagesAsync(blocksType);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Couldn't add the Block Grid section or the set to nothing and not set pages to the Optionality blocks demo");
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

        await AddPropertiesAsync(documentType, existing);

        documentType.AllowedTemplates = [template];
        documentType.SetDefaultTemplate(template);
        Check(await contentTypeService.CreateAsync(documentType, User), "Document Type");
        logger.LogInformation("Created the Optionality demo Document Type");
        return documentType;
    }

    /// <summary>Adds the demo properties the Document Type doesn't have yet, e.g. ones added to the demo since it was created.</summary>
    private async Task<IContentType> AddMissingPropertiesAsync(IContentType documentType)
    {
        if (Properties.All(p => documentType.PropertyTypeExists(p.Alias)))
        {
            return documentType;
        }

        await AddPropertiesAsync(documentType, (await dataTypeService.GetAllAsync()).ToArray());
        Check(await contentTypeService.UpdateAsync(documentType, User), "Document Type");
        logger.LogInformation("Added the new properties to the Optionality demo Document Type");
        return documentType;
    }

    private async Task AddPropertiesAsync(IContentType documentType, IDataType[] existing)
    {
        foreach ((string alias, string name, string innerName) in Properties.Where(p => !documentType.PropertyTypeExists(p.Alias)))
        {
            IDataType inner = existing.FirstOrDefault(d => d.Name == innerName) ?? await CreateInnerDataTypeAsync(innerName);
            string optionalName = $"Optional {innerName}";
            IDataType optional = existing.FirstOrDefault(d => d.Name == optionalName)
                ?? await CreateOptionalDataTypeAsync(optionalName, inner);
            documentType.AddPropertyType(
                new PropertyType(shortStringHelper, optional, alias) { Name = name, Description = $"Optionality wrapping \"{innerName}\"." },
                "content",
                "Content");
        }
    }

    /// <summary>The Data Types the demo wraps that aren't built in.</summary>
    private Task<IDataType> CreateInnerDataTypeAsync(string name) => name switch
    {
        SingleLinkDataTypeName => CreateSingleLinkDataTypeAsync(),
        TreepickerDataTypeName => CreateTreepickerDataTypeAsync(TreepickerDataTypeName, maxNumber: null),
        SingleNodeTreepickerDataTypeName => CreateTreepickerDataTypeAsync(SingleNodeTreepickerDataTypeName, maxNumber: 1),
        _ => throw new InvalidOperationException($"The built-in '{name}' Data Type wasn't found."),
    };

    private async Task<IDataType> CreateTreepickerDataTypeAsync(string name, int? maxNumber)
    {
        var configuration = new Dictionary<string, object> { ["startNode"] = new Dictionary<string, object> { ["type"] = "content" } };
        if (maxNumber is int max)
        {
            configuration["maxNumber"] = max;
        }

        var dataType = new DataType(propertyEditors[UmbracoConstants.PropertyEditors.Aliases.MultiNodeTreePicker]!, configurationSerializer)
        {
            Name = name,
            EditorUiAlias = "Umb.PropertyEditorUi.ContentPicker",
            ConfigurationData = configuration,
        };
        Check(await dataTypeService.CreateAsync(dataType, User), name);
        return dataType;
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
        // The pickers are filled in by SetPickerExamplesAsync, once there's media and more pages to pick.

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
    /// The example site's Document Types: a home page holding the site's settings, and a page with an
    /// Optionality override for each setting.
    /// </summary>
    private async Task<(IContentType Home, IContentType Page)> CreateSiteSchemaAsync(IContentType parentType)
    {
        IDataType[] dataTypes = (await dataTypeService.GetAllAsync()).ToArray();
        IDataType singleLink = dataTypes.FirstOrDefault(d => d.Name == SingleLinkDataTypeName) ?? await CreateSingleLinkDataTypeAsync();
        IDataType DataType(string name) => name == SingleLinkDataTypeName ? singleLink : dataTypes.First(d => d.Name == name);
        IDataType richText = DataType("Richtext editor");

        ITemplate pageTemplate = await templateService.GetAsync(SitePageDocumentTypeAlias)
            ?? await CreateTemplateAsync("Harbour Coffee Page", SitePageDocumentTypeAlias);
        var pageType = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = SitePageDocumentTypeAlias,
            Name = "Harbour Coffee Page",
            Icon = "icon-document",
            Description = "A page of the example site, which can override any of the site's settings, even with nothing.",
        };
        pageType.AddPropertyType(new PropertyType(shortStringHelper, richText, "bodyText") { Name = "Body text" }, "content", "Content");
        foreach ((string alias, string name, string dataType, _) in SiteSettings)
        {
            string optionalName = $"Optional {dataType}";
            IDataType optional = dataTypes.FirstOrDefault(d => d.Name == optionalName)
                ?? await CreateOptionalDataTypeAsync(optionalName, DataType(dataType));
            pageType.AddPropertyType(
                new PropertyType(shortStringHelper, optional, $"{alias}Override")
                {
                    Name = $"{name} override",
                    Description = "Replaces the site's setting on this page when \"Has value\" is on, even when it's empty.",
                },
                "overrides",
                "Overrides");
        }

        pageType.AllowedTemplates = [pageTemplate];
        pageType.SetDefaultTemplate(pageTemplate);
        Check(await contentTypeService.CreateAsync(pageType, User), "site page Document Type");

        ITemplate homeTemplate = await templateService.GetAsync(SiteHomeDocumentTypeAlias)
            ?? await CreateTemplateAsync("Harbour Coffee Home", SiteHomeDocumentTypeAlias);
        var homeType = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = SiteHomeDocumentTypeAlias,
            Name = "Harbour Coffee Home",
            Icon = "icon-home",
            Description = "The example site's home page, which holds the site's settings.",
            AllowedContentTypes = [new ContentTypeSort(pageType.Key, 0, pageType.Alias)],
        };
        homeType.AddPropertyType(new PropertyType(shortStringHelper, richText, "bodyText") { Name = "Body text" }, "content", "Content");
        foreach ((string alias, string name, string dataType, string description) in SiteSettings)
        {
            homeType.AddPropertyType(
                new PropertyType(shortStringHelper, DataType(dataType), alias) { Name = name, Description = description },
                "settings",
                "Settings");
        }

        homeType.AllowedTemplates = [homeTemplate];
        homeType.SetDefaultTemplate(homeTemplate);
        Check(await contentTypeService.CreateAsync(homeType, User), "site home Document Type");

        IContentType parent = contentTypeService.Get(parentType.Key)!;
        parent.AllowedContentTypes = [.. parent.AllowedContentTypes ?? [], new ContentTypeSort(homeType.Key, 1, homeType.Alias)];
        Check(await contentTypeService.UpdateAsync(parent, User), "Document Type");
        logger.LogInformation("Created the example site's Document Types");
        return (homeType, pageType);
    }

    /// <summary>A Multi URL Picker for one link, so its value is a <see cref="Umbraco.Cms.Core.Models.Link"/> rather than a list.</summary>
    private async Task<IDataType> CreateSingleLinkDataTypeAsync()
    {
        var dataType = new DataType(propertyEditors[UmbracoConstants.PropertyEditors.Aliases.MultiUrlPicker]!, configurationSerializer)
        {
            Name = SingleLinkDataTypeName,
            EditorUiAlias = "Umb.PropertyEditorUi.MultiUrlPicker",
            ConfigurationData = new Dictionary<string, object> { ["maxNumber"] = 1 },
        };
        Check(await dataTypeService.CreateAsync(dataType, User), SingleLinkDataTypeName);
        return dataType;
    }

    /// <summary>
    /// "Harbour Coffee", a small site whose pages each override some of its settings: with a different
    /// value, or with an empty one, which is what Optionality makes possible.
    /// </summary>
    private async Task CreateSitePagesAsync(IContent parent, IContentType homeType, IContentType pageType)
    {
        IDataType[] dataTypes = (await dataTypeService.GetAllAsync()).ToArray();
        Dictionary<string, Guid?> wrapped = SiteSettings.ToDictionary(
            s => s.Alias,
            s => (dataTypes.First(d => d.Name == $"Optional {s.DataType}").ConfigurationObject as OptionalityConfiguration)?.InnerDataTypeKey);

        void Override(IContent content, string setting, JsonNode? value) =>
            content.SetValue($"{setting}Override", Envelope(true, value, wrapped[setting]));

        static JsonObject RichText(string markup) => new() { ["markup"] = markup, ["blocks"] = null };

        IContent Page(string name, int parentId, IContentType type, string body)
        {
            IContent content = contentService.Create(name, parentId, type);
            content.SetValue("bodyText", RichText(body).ToJsonString());
            return content;
        }

        void Publish(IContent content)
        {
            contentService.Save(content);
            contentService.Publish(content, ["*"]);
        }

        IContent home = Page("Harbour Coffee", parent.Id, homeType, "<p>Speciality coffee, roasted by the harbour and delivered to your door.</p>");
        home.SetValue("titleSuffix", " | Harbour Coffee");
        home.SetValue("banner", RichText("<p>Free delivery on orders over £20 this week.</p>").ToJsonString());
        home.SetValue("deliveryCharge", 4);
        Publish(home);

        // Uses every one of the site's settings.
        Publish(Page("Menu", home.Id, pageType, "<p>Espresso, flat white, filter coffee and cold brew, with beans from our own roastery.</p>"));

        // Free delivery: an override of 0, which a plain Numeric couldn't tell apart from "use the site's".
        IContent subscription = Page("Coffee subscription", home.Id, pageType, "<p>A bag of freshly roasted beans every month.</p>");
        Override(subscription, "deliveryCharge", 0);
        Override(subscription, "banner", RichText("<p>Your first bag is half price.</p>"));
        Publish(subscription);

        // No banner, to keep checkout clear, and no header button, which would only link back here.
        IContent order = Page("Order online", home.Id, pageType, "<p>Choose your coffee and we'll have it with you tomorrow.</p>");
        Override(order, "banner", null);
        Override(order, "headerButton", null);
        Publish(order);

        // Shared on its own, so its title is just its name, and its button goes to the offer.
        IContent campaign = Page("Summer of cold brew", home.Id, pageType, "<p>Cold brew, steeped for 18 hours. Your first one is on us.</p>");
        Override(campaign, "titleSuffix", string.Empty);
        Override(campaign, "headerButton", new JsonArray(new JsonObject { ["name"] = "Claim your free cold brew", ["url"] = "https://example.com/cold-brew", ["type"] = "external" }));
        Publish(campaign);

        home.SetValue("headerButton", new JsonArray(new JsonObject { ["name"] = "Order online", ["type"] = "document", ["unique"] = order.Key, ["udi"] = Udi.Create(UmbracoConstants.UdiEntityType.Document, order.Key).ToString() }).ToJsonString());
        Publish(home);
        logger.LogInformation("Created the example site");
    }

    /// <summary>The block editors on the blocks page: property alias and name, the Data Type to wrap, and its editor and settings.</summary>
    private static (string Alias, string Name, string DataType, string EditorAlias, string EditorUiAlias, Func<Guid, Guid, Dictionary<string, object>> Configuration)[] BlockEditors =>
    [
        ("blockListTwoTypes", "Block List (two block types)", "Optionality Demo Block List (two block types)",
            UmbracoConstants.PropertyEditors.Aliases.BlockList, "Umb.PropertyEditorUi.BlockList",
            (text, quote) => new() { ["blocks"] = new[] { BlockType(text, "${ text }"), BlockType(quote, "${ quote }") } }),
        ("blockListInline", "Block List (inline editing)", "Optionality Demo Block List (inline editing)",
            UmbracoConstants.PropertyEditors.Aliases.BlockList, "Umb.PropertyEditorUi.BlockList",
            (text, quote) => new() { ["blocks"] = new[] { BlockType(text, "${ text }"), BlockType(quote, "${ quote }") }, ["useInlineEditingAsDefault"] = true }),
        ("blockGrid", "Block Grid", "Optionality Demo Block Grid",
            UmbracoConstants.PropertyEditors.Aliases.BlockGrid, "Umb.PropertyEditorUi.BlockGrid",
            (text, quote) => new()
            {
                ["blocks"] = new[] { GridBlockType(text, "${ text }"), GridBlockType(quote, "${ quote }") },
                ["gridColumns"] = 12,
            }),
        ("singleBlock", "Single Block", "Optionality Demo Single Block",
            UmbracoConstants.PropertyEditors.Aliases.SingleBlock, "Umb.PropertyEditorUi.BlockSingle",
            (_, quote) => new() { ["blocks"] = new[] { BlockType(quote, "${ quote }") } }),
    ];

    /// <summary>The block editor on the blocks page with this property alias.</summary>
    private static string BlockEditorDataType(string alias) => BlockEditors.Single(e => e.Alias == alias).DataType;

    /// <summary>The blocks demo's pages, in the order they were created.</summary>
    private IContent[] BlocksPages(IContentType blocksType) =>
        contentService.GetPagedOfTypes([blocksType.Id], 0, 100, out _, null).OrderBy(c => c.Id).ToArray();

    private static Dictionary<string, object> BlockType(Guid elementKey, string label) =>
        new() { ["contentElementTypeKey"] = elementKey, ["label"] = label };

    private static Dictionary<string, object> GridBlockType(Guid elementKey, string label) =>
        new() { ["contentElementTypeKey"] = elementKey, ["label"] = label, ["allowAtRoot"] = true, ["allowInAreas"] = true };

    /// <summary>
    /// A Document Type, allowed under the demo page, with a wrapped Block List of each kind, a Block
    /// Grid and a Single Block. A quote block has a mandatory field and one with a pattern, to try validation.
    /// </summary>
    private async Task<IContentType> CreateBlocksSchemaAsync(IContentType parentType)
    {
        IDataType[] dataTypes = (await dataTypeService.GetAllAsync()).ToArray();
        IContentType text = contentTypeService.Get(BlockElementTypeAlias) ?? await CreateBlockElementTypeAsync(dataTypes);
        IContentType quote = contentTypeService.Get(QuoteElementTypeAlias) ?? await CreateQuoteElementTypeAsync(dataTypes);

        ITemplate template = await templateService.GetAsync(BlocksDocumentTypeAlias)
            ?? await CreateTemplateAsync("Optionality Blocks Demo", BlocksDocumentTypeAlias);
        var blocksType = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = BlocksDocumentTypeAlias,
            Name = "Optionality Blocks Demo",
            Icon = "icon-brick",
            Description = "Block editors wrapped in Optionality.",
        };
        foreach ((string alias, string name, string dataTypeName, string editorAlias, string editorUiAlias, var configuration) in BlockEditors)
        {
            IDataType inner = dataTypes.FirstOrDefault(d => d.Name == dataTypeName)
                ?? await CreateDataTypeAsync(dataTypeName, editorAlias, editorUiAlias, configuration(text.Key, quote.Key));
            string optionalName = $"Optional {dataTypeName}";
            IDataType optional = dataTypes.FirstOrDefault(d => d.Name == optionalName)
                ?? await CreateOptionalDataTypeAsync(optionalName, inner);
            blocksType.AddPropertyType(
                new PropertyType(shortStringHelper, optional, alias) { Name = name, Description = $"Optionality wrapping \"{dataTypeName}\"." },
                "content",
                "Content");
        }

        // The inline Block List again, not wrapped, to compare the wrapped editors with.
        blocksType.AddPropertyType(
            new PropertyType(shortStringHelper, (await dataTypeService.GetAllAsync()).First(d => d.Name == BlockEditorDataType("blockListInline")), "blockListNotWrapped")
            {
                Name = "Block List (not wrapped)",
                Description = $"\"{BlockEditorDataType("blockListInline")}\" without Optionality, for comparison.",
            },
            "content",
            "Content");

        // A Block List (not wrapped) whose block holds a wrapped Block List, to try copying such a block.
        IContentType nested = contentTypeService.Get(NestedElementTypeAlias) ?? await CreateNestedElementTypeAsync();
        IDataType nestedList = (await dataTypeService.GetAllAsync()).FirstOrDefault(d => d.Name == NestedBlockListDataTypeName)
            ?? await CreateDataTypeAsync(
                NestedBlockListDataTypeName,
                UmbracoConstants.PropertyEditors.Aliases.BlockList,
                "Umb.PropertyEditorUi.BlockList",
                new() { ["blocks"] = new[] { BlockType(nested.Key, "Nested blocks") } });
        blocksType.AddPropertyType(
            new PropertyType(shortStringHelper, nestedList, "blockListNested")
            {
                Name = "Block List holding a wrapped Block List",
                Description = $"\"{NestedBlockListDataTypeName}\", not wrapped, whose block holds an Optionality-wrapped Block List.",
            },
            "content",
            "Content");

        blocksType.AllowedTemplates = [template];
        blocksType.SetDefaultTemplate(template);
        Check(await contentTypeService.CreateAsync(blocksType, User), "blocks Document Type");

        IContentType parent = contentTypeService.Get(parentType.Key)!;
        parent.AllowedContentTypes = [.. parent.AllowedContentTypes ?? [], new ContentTypeSort(blocksType.Key, 0, blocksType.Alias)];
        Check(await contentTypeService.UpdateAsync(parent, User), "Document Type");
        logger.LogInformation("Created the Optionality blocks demo Document Type");
        return blocksType;
    }

    private async Task<IContentType> CreateQuoteElementTypeAsync(IDataType[] dataTypes)
    {
        IDataType textstring = dataTypes.First(d => d.Name == "Textstring");
        var element = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = QuoteElementTypeAlias,
            Name = "Optionality Demo Quote",
            Icon = "icon-quote",
            IsElement = true,
        };
        element.AddPropertyType(new PropertyType(shortStringHelper, textstring, "quote") { Name = "Quote", Mandatory = true }, "content", "Content");
        element.AddPropertyType(
            new PropertyType(shortStringHelper, textstring, "author")
            {
                Name = "Author",
                ValidationRegExp = "^[A-Z].*",
                ValidationRegExpMessage = "Start the author's name with a capital letter.",
            },
            "content",
            "Content");
        Check(await contentTypeService.CreateAsync(element, User), "quote element type");
        return element;
    }

    /// <summary>An element type with an Optionality-wrapped Block List, for a block that holds blocks.</summary>
    private async Task<IContentType> CreateNestedElementTypeAsync()
    {
        IDataType wrapped = (await dataTypeService.GetAllAsync()).First(d => d.Name == $"Optional {BlockEditorDataType("blockListTwoTypes")}");
        var element = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = NestedElementTypeAlias,
            Name = "Optionality Demo Nested Blocks",
            Icon = "icon-layers",
            IsElement = true,
        };
        element.AddPropertyType(new PropertyType(shortStringHelper, wrapped, "blocks") { Name = "Blocks" }, "content", "Content");
        Check(await contentTypeService.CreateAsync(element, User), "nested blocks element type");
        return element;
    }

    private async Task<IDataType> CreateDataTypeAsync(string name, string editorAlias, string editorUiAlias, Dictionary<string, object> configuration)
    {
        var dataType = new DataType(propertyEditors[editorAlias]!, configurationSerializer)
        {
            Name = name,
            EditorUiAlias = editorUiAlias,
            ConfigurationData = configuration,
        };
        Check(await dataTypeService.CreateAsync(dataType, User), name);
        return dataType;
    }

    /// <summary>A page under the demo page with one block in each wrapped block editor.</summary>
    private async Task CreateBlocksPageAsync(IContent home, IContentType blocksType)
    {
        Guid textKey = contentTypeService.Get(BlockElementTypeAlias)!.Key;
        Guid quoteKey = contentTypeService.Get(QuoteElementTypeAlias)!.Key;
        IContent page = contentService.Create("Blocks demo", home.Id, blocksType);
        foreach (IPropertyType propertyType in blocksType.PropertyTypes)
        {
            IDataType? optional = await dataTypeService.GetAsync(propertyType.DataTypeKey);
            if (propertyType.Alias == "blockListNested" && optional is not null
                && (await dataTypeService.GetAllAsync()).FirstOrDefault(d => d.Name == BlockEditorDataType("blockListTwoTypes")) is { } wrappedList)
            {
                var envelope = new JsonObject
                {
                    ["hasValue"] = true,
                    ["value"] = BlockValue(wrappedList.EditorAlias, Text(textKey, "A text block in a wrapped Block List")),
                    ["dataType"] = wrappedList.Key,
                };
                Guid nestedKey = contentTypeService.Get(NestedElementTypeAlias)!.Key;
                page.SetValue(propertyType.Alias, BlockValue(optional.EditorAlias, Element(nestedKey, new JsonObject { ["alias"] = "blocks", ["value"] = envelope })).ToJsonString());
                continue;
            }

            if (propertyType.Alias == "blockListNotWrapped" && optional is not null)
            {
                page.SetValue(propertyType.Alias, BlockValue(optional.EditorAlias, Text(textKey, "A text block, not wrapped"), Quote(quoteKey, "A quote block, not wrapped", "Mary")).ToJsonString());
                continue;
            }

            if (optional?.ConfigurationObject is not OptionalityConfiguration { InnerDataTypeKey: Guid innerKey }
                || await dataTypeService.GetAsync(innerKey) is not { } inner)
            {
                continue;
            }

            JsonObject value = propertyType.Alias switch
            {
                "blockListTwoTypes" => BlockValue(inner.EditorAlias, Text(textKey, "A text block"), Quote(quoteKey, "A quote block", "Ada")),
                "blockListInline" => BlockValue(inner.EditorAlias, Text(textKey, "An inline text block"), Quote(quoteKey, "An inline quote block", "Grace")),
                "blockGrid" => BlockValue(inner.EditorAlias, Text(textKey, "A text block in a grid"), Quote(quoteKey, "A quote block in a grid", "Hedy")),
                _ => BlockValue(inner.EditorAlias, Quote(quoteKey, "A single quote block", "Joan")),
            };
            page.SetValue(propertyType.Alias, Envelope(true, value, innerKey));
        }

        contentService.Save(page);
        contentService.Publish(page, ["*"]);
        logger.LogInformation("Created the Optionality blocks demo page");

        static JsonObject Text(Guid elementKey, string text) => Element(elementKey, new JsonObject { ["alias"] = "text", ["value"] = text });

        static JsonObject Quote(Guid elementKey, string quote, string author) => Element(
            elementKey,
            new JsonObject { ["alias"] = "quote", ["value"] = quote },
            new JsonObject { ["alias"] = "author", ["value"] = author });

        static JsonObject Element(Guid elementKey, params JsonObject[] values) => new()
        {
            ["key"] = Guid.NewGuid(),
            ["contentTypeKey"] = elementKey,
            ["values"] = new JsonArray(values),
        };
    }

    /// <summary>
    /// Adds the wrapped Rich Text with blocks to the blocks Document Type, if it isn't there yet: a Rich
    /// Text Data Type whose toolbar can insert a callout block, whose heading is mandatory. The blocks pages
    /// get a value with a callout in it, so this also fills it in on a database created before it was added.
    /// </summary>
    private async Task AddRichTextBlocksAsync(IContentType blocksType)
    {
        if (blocksType.PropertyTypeExists(RichTextBlocksAlias))
        {
            return;
        }

        IDataType[] dataTypes = (await dataTypeService.GetAllAsync()).ToArray();
        IDataType? textstring = dataTypes.FirstOrDefault(d => d.Name == "Textstring");
        IDataType? textarea = dataTypes.FirstOrDefault(d => d.Name == "Textarea");
        IContentType? callout = contentTypeService.Get(CalloutElementTypeAlias);
        if (callout is null && (textstring is null || textarea is null))
        {
            logger.LogWarning("Skipped Rich Text with blocks in the blocks demo, as the built-in Textstring or Textarea Data Type is missing");
            return;
        }

        callout ??= await CreateCalloutElementTypeAsync(textstring!, textarea!);
        IDataType inner = dataTypes.FirstOrDefault(d => d.Name == RichTextBlocksDataTypeName)
            ?? await CreateDataTypeAsync(
                RichTextBlocksDataTypeName,
                UmbracoConstants.PropertyEditors.Aliases.RichText,
                "Umb.PropertyEditorUi.Tiptap",
                new()
                {
                    ["extensions"] = new[] { "Umb.Tiptap.RichTextEssentials", "Umb.Tiptap.Block", "Umb.Tiptap.Bold", "Umb.Tiptap.Italic", "Umb.Tiptap.TrailingNode" },
                    ["toolbar"] = new[] { new[] { new[] { "Umb.Tiptap.Toolbar.Bold", "Umb.Tiptap.Toolbar.Italic" }, new[] { "Umb.Tiptap.Toolbar.BlockPicker" } } },
                    ["blocks"] = new[] { BlockType(callout.Key, "${ heading }") },
                    ["maxImageSize"] = 500,
                    ["overlaySize"] = "medium",
                });
        string optionalName = $"Optional {RichTextBlocksDataTypeName}";
        IDataType optional = dataTypes.FirstOrDefault(d => d.Name == optionalName) ?? await CreateOptionalDataTypeAsync(optionalName, inner);

        blocksType.AddPropertyType(
            new PropertyType(shortStringHelper, optional, RichTextBlocksAlias)
            {
                Name = "Rich Text with blocks",
                Description = $"Optionality wrapping \"{RichTextBlocksDataTypeName}\", whose toolbar inserts a callout block.",
            },
            "content",
            "Content");
        Check(await contentTypeService.UpdateAsync(blocksType, User), "blocks Document Type");
        logger.LogInformation("Added Rich Text with blocks to the Optionality blocks demo Document Type");

        foreach (IContent page in BlocksPages(blocksType))
        {
            // Only published again if what's published is the whole page, as for the pickers.
            bool publish = page.Published && !page.Edited;
            page.SetValue(RichTextBlocksAlias, Envelope(true, RichTextWithCallout(callout.Key), inner.Key));
            contentService.Save(page);
            if (publish)
            {
                contentService.Publish(page, ["*"]);
            }
        }
    }

    /// <summary>
    /// Adds a section block with an area to the wrapped Block Grid, and a section holding a text block at the
    /// top of the "Blocks demo" page's grid, to show areas being rendered. Each step checks for itself whether
    /// it's done, so a later start finishes any that didn't: creating the section element type, allowing it in
    /// the Block Grid, and adding a section to the page. The section is added to the page's grid, keeping its
    /// blocks, and only if "Has value" is on and the page has no unpublished changes, which are left alone.
    /// </summary>
    private async Task AddGridSectionAsync(IContentType blocksType)
    {
        IDataType[] dataTypes = (await dataTypeService.GetAllAsync()).ToArray();
        string gridName = BlockEditorDataType("blockGrid");
        IDataType? grid = dataTypes.FirstOrDefault(d => d.Name == gridName);
        IDataType? textstring = dataTypes.FirstOrDefault(d => d.Name == "Textstring");
        IContentType? section = contentTypeService.Get(SectionElementTypeAlias);
        if (grid is null || (section is null && textstring is null))
        {
            logger.LogWarning("Skipped the Block Grid section in the blocks demo, as its Block Grid or the built-in Textstring Data Type is missing");
            return;
        }

        section ??= await CreateSectionElementTypeAsync(textstring!);

        // Added to the Block Grid's block types, keeping any changes made to it in the backoffice.
        JsonObject configuration = JsonSerializer.SerializeToNode(grid.ConfigurationData)!.AsObject();
        JsonArray blocks = configuration["blocks"] as JsonArray ?? [];
        if (!blocks.Any(b => IsKey(b?["contentElementTypeKey"], section.Key)))
        {
            blocks.Add(new JsonObject
            {
                ["contentElementTypeKey"] = section.Key,
                ["label"] = "${ heading }",
                ["allowAtRoot"] = true,
                ["allowInAreas"] = false,
                ["areaGridColumns"] = 12,
                ["areas"] = new JsonArray(new JsonObject
                {
                    ["key"] = SectionAreaKey,
                    ["alias"] = "main",
                    ["columnSpan"] = 12,
                    ["rowSpan"] = 1,
                }),
            });
            configuration["blocks"] = blocks;
            grid.ConfigurationData = JsonSerializer.Deserialize<Dictionary<string, object>>(configuration.ToJsonString())!;
            Check(await dataTypeService.UpdateAsync(grid, User), gridName);
            logger.LogInformation("Added a section block with an area to the Optionality blocks demo's Block Grid");
        }

        if (contentTypeService.Get(BlockElementTypeAlias) is { } text)
        {
            AddSectionToBlocksPage(blocksType, section.Key, text.Key);
        }
    }

    private async Task<IContentType> CreateSectionElementTypeAsync(IDataType textstring)
    {
        var section = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = SectionElementTypeAlias,
            Name = "Optionality Demo Section",
            Icon = "icon-layout",
            IsElement = true,
        };
        section.AddPropertyType(new PropertyType(shortStringHelper, textstring, "heading") { Name = "Heading" }, "content", "Content");
        Check(await contentTypeService.CreateAsync(section, User), "section element type");
        return section;
    }

    /// <summary>Puts a section holding a text block at the top of the "Blocks demo" page's grid, if it hasn't got a section.</summary>
    private void AddSectionToBlocksPage(IContentType blocksType, Guid sectionKey, Guid textKey)
    {
        IContent? page = BlocksPages(blocksType).FirstOrDefault(p => BlocksStatePages.All(s => s.Key != p.Key));
        if (page is null || page.GetValue("blockGrid") is not string stored || JsonNode.Parse(stored) is not JsonObject envelope)
        {
            return;
        }

        // The wrapped value is a JSON object, or JSON text if it was saved that way.
        JsonNode? value = envelope["value"];
        if (value is JsonValue json && json.TryGetValue(out string? valueText))
        {
            value = JsonNode.Parse(valueText);
        }

        JsonArray? contentData = value?["contentData"] as JsonArray;
        if (contentData?.Any(c => IsKey(c?["contentTypeKey"], sectionKey)) == true)
        {
            return;
        }

        if (envelope["hasValue"]?.GetValue<bool>() != true || value?["layout"]?[UmbracoConstants.PropertyEditors.Aliases.BlockGrid] is not JsonArray layout)
        {
            logger.LogInformation("Didn't add a section to the blocks demo page's Block Grid, as it's not set, or set to nothing");
            return;
        }

        if (!page.Published || page.Edited)
        {
            logger.LogInformation("Didn't add a section to the blocks demo page's Block Grid, as the page has unpublished changes");
            return;
        }

        Guid sectionBlock = Guid.NewGuid(), textBlock = Guid.NewGuid();
        layout.Insert(0, new JsonObject
        {
            ["contentKey"] = sectionBlock,
            ["columnSpan"] = 12,
            ["rowSpan"] = 1,
            ["areas"] = new JsonArray(new JsonObject
            {
                ["key"] = SectionAreaKey,
                ["items"] = new JsonArray(new JsonObject { ["contentKey"] = textBlock, ["columnSpan"] = 12, ["rowSpan"] = 1, ["areas"] = new JsonArray() }),
            }),
        });
        if (contentData is null)
        {
            contentData = [];
            value!["contentData"] = contentData;
        }

        contentData.Add(new JsonObject
        {
            ["key"] = sectionBlock,
            ["contentTypeKey"] = sectionKey,
            ["values"] = new JsonArray(new JsonObject { ["alias"] = "heading", ["value"] = "A section with an area" }),
        });
        contentData.Add(new JsonObject
        {
            ["key"] = textBlock,
            ["contentTypeKey"] = textKey,
            ["values"] = new JsonArray(new JsonObject { ["alias"] = "text", ["value"] = "A text block in the section's area" }),
        });
        if (value!["expose"] is not JsonArray expose)
        {
            expose = [];
            value["expose"] = expose;
        }

        expose.Add(new JsonObject { ["contentKey"] = sectionBlock, ["culture"] = null, ["segment"] = null });
        expose.Add(new JsonObject { ["contentKey"] = textBlock, ["culture"] = null, ["segment"] = null });
        if (value.Parent is null)
        {
            envelope["value"] = value;
        }

        page.SetValue("blockGrid", envelope.ToJsonString());
        contentService.Save(page);
        contentService.Publish(page, ["*"]);
        logger.LogInformation("Added a section with an area to the top of the blocks demo page's Block Grid");
    }

    /// <summary>Whether a JSON node is this key, as text.</summary>
    private static bool IsKey(JsonNode? node, Guid key) =>
        node is JsonValue value && value.TryGetValue(out string? text) && Guid.TryParse(text, out Guid parsed) && parsed == key;

    /// <summary>
    /// Pages beside "Blocks demo" whose wrapped editors are all set to nothing, or all not set, if they
    /// aren't there yet. They're found by their keys. The editors that aren't wrapped are left empty.
    /// </summary>
    private async Task CreateBlocksStatePagesAsync(IContentType blocksType)
    {
        IContent? home = contentService.GetRootContent().FirstOrDefault(c => c.ContentType.Alias == DocumentTypeAlias);
        if (home is null)
        {
            return;
        }

        foreach ((Guid key, string name, bool hasValue) in BlocksStatePages)
        {
            if (contentService.GetById(key) is not null)
            {
                continue;
            }

            IContent page = contentService.Create(name, home.Id, blocksType);
            page.Key = key;
            foreach (IPropertyType propertyType in blocksType.PropertyTypes)
            {
                if (await dataTypeService.GetAsync(propertyType.DataTypeKey) is { ConfigurationObject: OptionalityConfiguration { InnerDataTypeKey: Guid innerKey } })
                {
                    page.SetValue(propertyType.Alias, Envelope(hasValue, null, innerKey));
                }
            }

            contentService.Save(page);
            contentService.Publish(page, ["*"]);
            logger.LogInformation("Created the Optionality blocks demo page {Name}", name);
        }
    }

    private async Task<IContentType> CreateCalloutElementTypeAsync(IDataType textstring, IDataType textarea)
    {
        var element = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = CalloutElementTypeAlias,
            Name = "Optionality Demo Callout",
            Icon = "icon-alert",
            IsElement = true,
        };
        element.AddPropertyType(
            new PropertyType(shortStringHelper, textstring, "heading") { Name = "Heading", Mandatory = true },
            "content",
            "Content");
        element.AddPropertyType(new PropertyType(shortStringHelper, textarea, "text") { Name = "Text" }, "content", "Content");
        Check(await contentTypeService.CreateAsync(element, User), "callout element type");
        return element;
    }

    /// <summary>
    /// Rich text with a callout block between two paragraphs, as the backoffice saves it: Rich Text's value
    /// type is text, so its JSON is stored as text.
    /// </summary>
    private static string RichTextWithCallout(Guid calloutKey)
    {
        Guid key = Guid.NewGuid();
        return new JsonObject
        {
            ["markup"] = $"<p>Rich text with a callout block in it:</p><umb-rte-block data-content-key=\"{key}\"><!--Umbraco-Block--></umb-rte-block><p>And more text after the block.</p>",
            ["blocks"] = new JsonObject
            {
                ["layout"] = new JsonObject
                {
                    [UmbracoConstants.PropertyEditors.Aliases.RichText] = new JsonArray(new JsonObject { ["contentKey"] = key }),
                },
                ["contentData"] = new JsonArray(new JsonObject
                {
                    ["key"] = key,
                    ["contentTypeKey"] = calloutKey,
                    ["values"] = new JsonArray(
                        new JsonObject { ["alias"] = "heading", ["value"] = "A callout block" },
                        new JsonObject { ["alias"] = "text", ["value"] = "Inserted into wrapped rich text." }),
                }),
                ["settingsData"] = new JsonArray(),
                ["expose"] = new JsonArray(new JsonObject { ["contentKey"] = key, ["culture"] = null, ["segment"] = null }),
            },
        }.ToJsonString();
    }

    /// <summary>A block editor's value holding the given blocks, in its own layout.</summary>
    private static JsonObject BlockValue(string editorAlias, params JsonObject[] blocks)
    {
        JsonNode Layout(JsonObject block) => editorAlias == UmbracoConstants.PropertyEditors.Aliases.BlockGrid
            ? new JsonObject { ["contentKey"] = block["key"]!.DeepClone(), ["columnSpan"] = 12, ["rowSpan"] = 1, ["areas"] = new JsonArray() }
            : new JsonObject { ["contentKey"] = block["key"]!.DeepClone() };

        return new JsonObject
        {
            ["layout"] = new JsonObject { [editorAlias] = new JsonArray(blocks.Select(Layout).ToArray()) },
            ["contentData"] = new JsonArray(blocks.Select(b => (JsonNode)b.DeepClone()).ToArray()),
            ["settingsData"] = new JsonArray(),
            ["expose"] = new JsonArray(blocks.Select(b => (JsonNode)new JsonObject { ["contentKey"] = b["key"]!.DeepClone(), ["culture"] = null, ["segment"] = null }).ToArray()),
        };
    }

    /// <summary>
    /// Fills in the demo page's pickers, which need media and other pages to pick. Only properties that
    /// have never had a value are set, so this also fills in pickers added to the demo since it was
    /// created, and leaves any changed in the backoffice alone.
    /// </summary>
    private async Task SetPickerExamplesAsync(IContent home)
    {
        string[] pickers = ["optionalMediaPicker", "optionalMultipleMediaPicker", "optionalSingleLink", "optionalMultinodeTreepicker", "optionalSingleNodeTreepicker"];
        IContent page = contentService.GetById(home.Key)!;
        if (pickers.All(alias => !page.HasProperty(alias) || page.GetValue(alias) is not null))
        {
            return;
        }

        // Only published again if what's published is the whole page: publishing a page with unpublished
        // changes would publish those too, and an unpublished page would be published.
        bool publish = page.Published && !page.Edited;

        IMedia[] images = EnsureDemoImages();
        IContent[] Children(int parentId, int take) =>
            contentService.GetPagedChildren(parentId, 0, take, out _, null, null, Ordering.By("sortOrder"), false).ToArray();
        IContent? site = Children(page.Id, 10).FirstOrDefault(c => c.ContentType.Alias == SiteHomeDocumentTypeAlias);
        IContent[] sitePages = site is null ? [] : Children(site.Id, 2);

        var wrapped = new Dictionary<string, Guid>();
        foreach (IPropertyType propertyType in contentTypeService.Get(page.ContentType.Key)!.CompositionPropertyTypes)
        {
            if ((await dataTypeService.GetAsync(propertyType.DataTypeKey))?.ConfigurationObject is OptionalityConfiguration { InnerDataTypeKey: Guid innerKey })
            {
                wrapped[propertyType.Alias] = innerKey;
            }
        }

        void Set(string alias, bool hasValue, object? value)
        {
            if (page.HasProperty(alias) && page.GetValue(alias) is null)
            {
                page.SetValue(alias, Envelope(hasValue, value, wrapped.TryGetValue(alias, out Guid key) ? key : null));
            }
        }

        // The Media Picker's stored value: one entry per picked item, each with its own key.
        static JsonArray Media(params IMedia[] media) => new([.. media.Select(m => (JsonNode)new JsonObject
        {
            ["key"] = Guid.NewGuid(),
            ["mediaKey"] = m.Key,
            ["mediaTypeAlias"] = m.ContentType.Alias,
            ["crops"] = new JsonArray(),
            ["focalPoint"] = null,
        })]);

        // Set, with a picked image.
        Set("optionalMediaPicker", true, Media(images[0]));
        Set("optionalMultipleMediaPicker", true, Media(images));
        // A Multi URL Picker limited to one link is a Link, not a list.
        Set("optionalSingleLink", true, site is null
            ? null
            : new JsonArray(new JsonObject { ["name"] = site.Name, ["type"] = "document", ["unique"] = site.Key, ["udi"] = Udi.Create(UmbracoConstants.UdiEntityType.Document, site.Key).ToString() }));
        // Stored as a comma-separated list of UDIs.
        Set("optionalMultinodeTreepicker", true, string.Join(',', sitePages.Select(p => Udi.Create(UmbracoConstants.UdiEntityType.Document, p.Key).ToString())));
        // A Multinode Treepicker limited to one item is an IPublishedContent, not a list.
        Set("optionalSingleNodeTreepicker", true, sitePages.LastOrDefault() is { } picked ? Udi.Create(UmbracoConstants.UdiEntityType.Document, picked.Key).ToString() : string.Empty);

        OperationResult saved = contentService.Save(page);
        if (!saved.Success)
        {
            logger.LogWarning("Couldn't save the Optionality demo page's pickers: {Result}", saved.Result);
            return;
        }

        if (!publish)
        {
            logger.LogInformation("Set the Optionality demo page's pickers, but didn't publish them, as the page has unpublished changes or isn't published");
            return;
        }

        PublishResult published = contentService.Publish(page, ["*"]);
        if (!published.Success)
        {
            logger.LogWarning("Saved the Optionality demo page's pickers, but couldn't publish them: {Result}", published.Result);
            return;
        }

        logger.LogInformation("Set and published the Optionality demo page's pickers");
    }

    /// <summary>The demo's images, created in the media library's root if they're missing.</summary>
    private IMedia[] EnsureDemoImages()
    {
        IMedia[] root = mediaService.GetRootMedia().ToArray();
        return DemoImages.Select(image => root.FirstOrDefault(m => m.Name == image.Name) ?? CreateImage(image.Name, image.File)).ToArray();
    }

    private IMedia CreateImage(string name, string file)
    {
        IMedia media = mediaService.CreateMedia(name, UmbracoConstants.System.Root, UmbracoConstants.Conventions.MediaTypes.Image);
        using (FileStream stream = System.IO.File.OpenRead(Path.Combine(environment.ContentRootPath, "DemoSite", "Media", file)))
        {
            media.SetValue(mediaFileManager, mediaUrlGenerators, shortStringHelper, contentTypeBaseServiceProvider, UmbracoConstants.Conventions.Media.File, file, stream);
        }

        mediaService.Save(media);
        return media;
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
