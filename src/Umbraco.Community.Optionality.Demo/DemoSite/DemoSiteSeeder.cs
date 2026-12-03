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
/// Anything that already exists is left alone, so edits made in the backoffice survive restarts.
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
                CreateSamplePage(documentType);
            }

            if (contentTypeService.Get(VariantDocumentTypeAlias) is null)
            {
                await CreateVariantDemoAsync(documentType);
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
        IContentType blockElement = await CreateBlockElementTypeAsync(existing);
        existing = [.. existing, await CreateBlockListDataTypeAsync(existing, blockElement)];

        ITemplate template = await CreateTemplateAsync("Optionality Demo", DocumentTypeAlias);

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
            IDataType optional = await CreateOptionalDataTypeAsync($"Optional {innerName}", inner);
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
                    ["blocks"] = new[] { new Dictionary<string, object> { ["contentElementTypeKey"] = blockElement.Key, ["label"] = "{{ text }}" } },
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
    private void CreateSamplePage(IContentType documentType)
    {
        IContent page = contentService.Create("Optionality Demo", UmbracoConstants.System.Root, documentType);
        Guid blockKey = Guid.NewGuid();
        Guid elementKey = contentTypeService.Get(BlockElementTypeAlias)!.Key;

        // Set but false: the difference between "off" and "not answered".
        page.SetValue("optionalToggle", Envelope(true, false));
        // Set but empty: an explicit blank, rather than no value.
        page.SetValue("optionalTextstring", Envelope(true, string.Empty));
        // Not set: the inner value is kept, so ticking "Has value" again restores it, but it isn't output.
        page.SetValue("optionalTextarea", Envelope(false, "This text is kept but not shown, because Has value is off."));
        page.SetValue("optionalInteger", Envelope(true, 0));
        page.SetValue("optionalMultiUrlPicker", Envelope(true, new JsonArray(
            new JsonObject { ["name"] = "Umbraco", ["url"] = "https://umbraco.com", ["target"] = "_blank", ["type"] = "external" })));
        page.SetValue("optionalRichText", Envelope(true, new JsonObject { ["markup"] = "<p>Rich text with <strong>formatting</strong>.</p>", ["blocks"] = null }));
        page.SetValue("optionalBlockList", Envelope(true, new JsonObject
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
        }));
        // The media picker is left unset: there's no media in a fresh install.

        contentService.Save(page);

        // Picks the page itself, so the content picker has something to show. Values set here are
        // stored as-is, so this is the UDI the Content Picker's value editor saves.
        page.SetValue("optionalContentPicker", Envelope(true, Udi.Create(UmbracoConstants.UdiEntityType.Document, page.Key).ToString()));
        contentService.Save(page);
        contentService.Publish(page, ["*"]);
        logger.LogInformation("Created the Optionality demo page");
    }

    /// <summary>
    /// A second language and a culture-variant page under the demo page, with different Optionality
    /// values per culture: the "Has value" toggle and the value are both stored per culture.
    /// </summary>
    private async Task CreateVariantDemoAsync(IContentType parentType)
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
        IDataType Optional(string innerName) => dataTypes.First(d => d.Name == $"Optional {innerName}");

        ITemplate template = await CreateTemplateAsync("Optionality Variant Demo", VariantDocumentTypeAlias);
        var variantType = new ContentType(shortStringHelper, UmbracoConstants.System.Root)
        {
            Alias = VariantDocumentTypeAlias,
            Name = "Optionality Variant Demo",
            Icon = "icon-globe",
            Variations = ContentVariation.Culture,
            Description = "Culture-variant Optionality properties.",
        };
        foreach ((string alias, string name, string inner) in new[]
        {
            ("variantTextstring", "Textstring (varies by culture)", "Textstring"),
            ("variantToggle", "Toggle (varies by culture)", "True/false"),
            ("invariantTextstring", "Textstring (shared)", "Textstring"),
        })
        {
            variantType.AddPropertyType(
                new PropertyType(shortStringHelper, Optional(inner), alias)
                {
                    Name = name,
                    Variations = alias.StartsWith("variant") ? ContentVariation.Culture : ContentVariation.Nothing,
                },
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

        IContent? home = contentService.GetRootContent().FirstOrDefault(c => c.ContentType.Alias == DocumentTypeAlias);
        if (home is null)
        {
            return;
        }

        IContent page = contentService.Create("Variant demo", home.Id, variantType);
        page.SetCultureName("Variant demo", defaultCulture);
        page.SetCultureName("Variant-demo", SecondCulture);
        page.SetValue("variantTextstring", Envelope(true, "Set in the default language"), defaultCulture);
        page.SetValue("variantTextstring", Envelope(false, "Kept, but not set in Danish"), SecondCulture);
        page.SetValue("variantToggle", Envelope(false, null), defaultCulture);
        page.SetValue("variantToggle", Envelope(true, 1), SecondCulture);
        page.SetValue("invariantTextstring", Envelope(true, "The same in every language"));
        contentService.Save(page);
        contentService.Publish(page, ["*"]);
        logger.LogInformation("Created the Optionality variant demo page");
    }

    private static string Envelope(bool hasValue, object? value) =>
        new JsonObject { ["hasValue"] = hasValue, ["value"] = JsonSerializer.SerializeToNode(value) }.ToJsonString();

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
