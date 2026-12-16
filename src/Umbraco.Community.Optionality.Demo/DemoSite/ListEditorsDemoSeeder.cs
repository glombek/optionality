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
using UmbracoAliases = Umbraco.Cms.Core.Constants.PropertyEditors.Aliases;
using UmbracoConstants = Umbraco.Cms.Core.Constants;

namespace Umbraco.Community.Optionality.Demo.DemoSite;

/// <summary>
/// Adds the list editors to the demo page, in its "Tags and lists" group: Tags, a Dropdown, a
/// multiple Dropdown, a Checkbox list and a Radiobox, each wrapped in Optionality. The built-in
/// Dropdown, Checkbox list and Radiobox Data Types have no options, so this creates its own, with
/// coffee options, and a Tags Data Type with its own tag group. Runs after <see cref="DemoSiteSeeder"/>,
/// and like it only creates what's missing, so it also adds these to a demo created before them, and
/// leaves values changed in the backoffice alone.
/// </summary>
public class ListEditorsDemoSeeder(
    IRuntimeState runtimeState,
    IDataTypeService dataTypeService,
    IContentTypeService contentTypeService,
    IContentService contentService,
    PropertyEditorCollection propertyEditors,
    IConfigurationEditorJsonSerializer configurationSerializer,
    IShortStringHelper shortStringHelper,
    ILogger<ListEditorsDemoSeeder> logger)
    : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    public const string TagGroup = "coffee";

    private const string GroupAlias = "lists";
    private const string GroupName = "Tags and lists";

    private static readonly string[] Roasts = ["Light", "Medium", "Dark"];
    private static readonly string[] BrewMethods = ["Espresso", "Filter", "Cold brew"];
    private static readonly string[] Grinds = ["Whole bean", "Ground"];

    /// <summary>The wrapped Data Types: name, editor, editor UI and configuration.</summary>
    private static readonly (string Name, string Editor, string EditorUi, Dictionary<string, object> Configuration)[] InnerDataTypes =
    [
        ("Coffee Tags", UmbracoAliases.Tags, "Umb.PropertyEditorUi.Tags", new() { ["group"] = TagGroup, ["storageType"] = "Json" }),
        ("Roast", UmbracoAliases.DropDownListFlexible, "Umb.PropertyEditorUi.Dropdown", new() { ["multiple"] = false, ["items"] = Roasts }),
        ("Roasts", UmbracoAliases.DropDownListFlexible, "Umb.PropertyEditorUi.Dropdown", new() { ["multiple"] = true, ["items"] = Roasts }),
        ("Brew methods", UmbracoAliases.CheckBoxList, "Umb.PropertyEditorUi.CheckBoxList", new() { ["items"] = BrewMethods }),
        ("Grind", UmbracoAliases.RadioButtonList, "Umb.PropertyEditorUi.RadioButtonList", new() { ["items"] = Grinds }),
    ];

    /// <summary>The properties: alias, name, the Data Type to wrap, and the sample page's value.</summary>
    private static readonly (string Alias, string Name, string InnerDataType, bool HasValue, string? Value)[] Properties =
    [
        // Set: the Tags editor stores a JSON array as text.
        ("optionalTags", "Tags", "Coffee Tags", true, """["espresso","single origin"]"""),
        // Set: a Dropdown stores a JSON array as text, even when it isn't multiple.
        ("optionalDropdown", "Dropdown", "Roast", true, """["Medium"]"""),
        // Set to nothing: an empty list, rather than null.
        ("optionalDropdownMultiple", "Dropdown (multiple)", "Roasts", true, null),
        ("optionalCheckboxList", "Checkbox list", "Brew methods", true, """["Espresso","Cold brew"]"""),
        // Not set: the option is kept, so turning "Has value" on again restores it, but it isn't output.
        ("optionalRadiobox", "Radiobox", "Grind", false, "Ground"),
    ];

    private static Guid User => UmbracoConstants.Security.SuperUserKey;

    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtimeState.Level != RuntimeLevel.Run || contentTypeService.Get(DemoSiteSeeder.DocumentTypeAlias) is not { } documentType)
        {
            return;
        }

        try
        {
            Dictionary<string, Guid> wrapped = await AddPropertiesAsync(documentType);
            if (contentService.GetRootContent().FirstOrDefault(c => c.ContentType.Alias == DemoSiteSeeder.DocumentTypeAlias) is { } page)
            {
                SetValues(page, wrapped);
            }
        }
        catch (Exception ex)
        {
            // The demo is a convenience; a seeding problem shouldn't stop the site starting.
            logger.LogError(ex, "Couldn't add the list editors to the Optionality demo");
        }
    }

    /// <summary>Adds the properties the Document Type doesn't have yet, and gives each property's wrapped Data Type key.</summary>
    private async Task<Dictionary<string, Guid>> AddPropertiesAsync(IContentType documentType)
    {
        IDataType[] existing = (await dataTypeService.GetAllAsync()).ToArray();
        var wrapped = new Dictionary<string, Guid>();
        bool added = false;
        foreach ((string alias, string name, string innerName, _, _) in Properties)
        {
            IDataType inner = existing.FirstOrDefault(d => d.Name == innerName) ?? await CreateInnerDataTypeAsync(innerName);
            wrapped[alias] = inner.Key;
            if (documentType.PropertyTypeExists(alias))
            {
                continue;
            }

            string optionalName = $"Optional {innerName}";
            IDataType optional = existing.FirstOrDefault(d => d.Name == optionalName) ?? await CreateOptionalDataTypeAsync(optionalName, inner);
            documentType.AddPropertyType(
                new PropertyType(shortStringHelper, optional, alias) { Name = name, Description = $"Optionality wrapping \"{innerName}\"." },
                GroupAlias,
                GroupName);
            added = true;
        }

        if (added)
        {
            Check(await contentTypeService.UpdateAsync(documentType, User), "Document Type");
            logger.LogInformation("Added the list editors to the Optionality demo Document Type");
        }

        return wrapped;
    }

    private async Task<IDataType> CreateInnerDataTypeAsync(string name)
    {
        (_, string editor, string editorUi, Dictionary<string, object> configuration) = InnerDataTypes.Single(d => d.Name == name);
        var dataType = new DataType(propertyEditors[editor]!, configurationSerializer)
        {
            Name = name,
            EditorUiAlias = editorUi,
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

    /// <summary>Sets the sample values of properties that have never had one, and publishes the page.</summary>
    private void SetValues(IContent home, Dictionary<string, Guid> wrapped)
    {
        IContent page = contentService.GetById(home.Key)!;
        var unset = Properties.Where(p => page.HasProperty(p.Alias) && page.GetValue(p.Alias) is null).ToArray();
        if (unset.Length == 0)
        {
            return;
        }

        foreach ((string alias, _, _, bool hasValue, string? value) in unset)
        {
            // Saved envelopes record the wrapped Data Type, as the backoffice saves them.
            var envelope = new JsonObject { ["hasValue"] = hasValue, ["value"] = JsonValue.Create(value), ["dataType"] = wrapped[alias] };
            page.SetValue(alias, envelope.ToJsonString());
        }

        contentService.Save(page);
        contentService.Publish(page, ["*"]);
        logger.LogInformation("Set the Optionality demo page's list editors");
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
