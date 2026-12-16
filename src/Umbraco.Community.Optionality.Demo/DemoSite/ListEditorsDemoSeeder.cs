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
/// coffee options, and a Tags Data Type with its own tag group. Runs after <see cref="DemoSiteSeeder"/>.
/// </summary>
/// <remarks>
/// <para>
/// On every start it adds the demo properties the Document Type is missing, so an existing database
/// (e.g. one made before these examples) gets them too, and gives the page's new properties their
/// sample values. Properties that exist are left alone, as are their Data Types and values that have
/// been set in the backoffice. The exception is a demo property deleted from the Document Type, which
/// comes back on the next start, as it can't be told apart from one that's new to the demo.
/// </para>
/// <para>
/// The page is only published again if it was published with no unpublished changes; otherwise the
/// sample values are only saved, so drafts aren't published and an unpublished page stays unpublished.
/// </para>
/// </remarks>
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

    // The alias the backoffice gives a group with this name, so saving the Document Type there doesn't change it.
    private const string GroupAlias = "tagsAndLists";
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
            await AddPropertiesAsync(documentType);
            if (contentService.GetRootContent().FirstOrDefault(c => c.ContentType.Alias == DemoSiteSeeder.DocumentTypeAlias) is { } page)
            {
                await SetValuesAsync(page);
            }
        }
        catch (Exception ex)
        {
            // The demo is a convenience; a seeding problem shouldn't stop the site starting.
            logger.LogError(ex, "Couldn't add the list editors to the Optionality demo");
        }
    }

    /// <summary>
    /// Adds the properties the Document Type doesn't have yet. Properties it already has are left
    /// alone, even if they've been renamed or given another Data Type, and so are their Data Types.
    /// </summary>
    private async Task AddPropertiesAsync(IContentType documentType)
    {
        var missing = Properties.Where(p => !documentType.PropertyTypeExists(p.Alias)).ToArray();
        if (missing.Length == 0)
        {
            return;
        }

        // The group may have another alias, e.g. "lists" from an earlier demo: adding to a new group
        // with the same name would stop the backoffice saving the Document Type.
        string groupAlias = documentType.PropertyGroups.FirstOrDefault(g => g.Alias == GroupAlias)?.Alias
            ?? documentType.PropertyGroups.FirstOrDefault(g => g.Name == GroupName)?.Alias
            ?? GroupAlias;
        List<IDataType> existing = [.. await dataTypeService.GetAllAsync()];
        var added = new List<string>();
        foreach ((string alias, string name, string innerName, _, _) in missing)
        {
            if (await FindOrCreateInnerDataTypeAsync(innerName, existing) is not { } inner
                || await FindOrCreateOptionalDataTypeAsync($"Optional {innerName}", inner, existing) is not { } optional)
            {
                continue;
            }

            documentType.AddPropertyType(
                new PropertyType(shortStringHelper, optional, alias) { Name = name, Description = $"Optionality wrapping \"{inner.Name}\"." },
                groupAlias,
                GroupName);
            added.Add(alias);
        }

        if (added.Count > 0)
        {
            Check(await contentTypeService.UpdateAsync(documentType, User), "Document Type");
            logger.LogInformation("Added {Properties} to the Optionality demo Document Type", string.Join(", ", added));
        }
    }

    /// <summary>
    /// The Data Type to wrap: the one with the demo's name, if it uses the expected editor, or a new
    /// one if there's none with that name. <c>null</c> (and a warning) if the name is used by a Data
    /// Type with another editor.
    /// </summary>
    private async Task<IDataType?> FindOrCreateInnerDataTypeAsync(string name, List<IDataType> existing)
    {
        string editor = InnerDataTypes.Single(d => d.Name == name).Editor;
        IDataType[] named = existing.Where(d => d.Name == name).ToArray();
        if (named.FirstOrDefault(d => d.EditorAlias == editor) is { } found)
        {
            return found;
        }

        if (named.Length > 0)
        {
            logger.LogWarning(
                "Didn't add the Optionality demo property wrapping \"{Name}\": a Data Type with that name uses {Editor}, not {Expected}",
                name,
                named[0].EditorAlias,
                editor);
            return null;
        }

        IDataType created = await CreateInnerDataTypeAsync(name);
        existing.Add(created);
        return created;
    }

    /// <summary>
    /// The Optionality Data Type wrapping <paramref name="inner"/>: preferably the one named
    /// <paramref name="name"/>, otherwise any that wraps it, otherwise a new one. <c>null</c> (and a
    /// warning) if there's none and the name is used by a Data Type that wraps something else.
    /// </summary>
    private async Task<IDataType?> FindOrCreateOptionalDataTypeAsync(string name, IDataType inner, List<IDataType> existing)
    {
        IDataType[] wrapping = existing
            .Where(d => d.ConfigurationObject is OptionalityConfiguration { InnerDataTypeKey: Guid key } && key == inner.Key)
            .ToArray();
        if ((wrapping.FirstOrDefault(d => d.Name == name) ?? wrapping.FirstOrDefault()) is { } found)
        {
            return found;
        }

        if (existing.Any(d => d.Name == name))
        {
            logger.LogWarning(
                "Didn't add the Optionality demo property wrapping \"{Inner}\": the \"{Name}\" Data Type doesn't wrap it ({Key})",
                inner.Name,
                name,
                inner.Key);
            return null;
        }

        IDataType created = await CreateOptionalDataTypeAsync(name, inner);
        existing.Add(created);
        return created;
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

    /// <summary>
    /// Sets the sample values of properties that have never had one, if they still wrap a Data Type
    /// with the demo's editor. The page is only published again if it was published with no
    /// unpublished changes; otherwise the values are only saved.
    /// </summary>
    private async Task SetValuesAsync(IContent home)
    {
        IContent page = contentService.GetById(home.Key)!;
        var unset = Properties.Where(p => page.HasProperty(p.Alias) && page.GetValue(p.Alias) is null).ToArray();
        if (unset.Length == 0)
        {
            return;
        }

        // Publishing a page with unpublished changes would publish those too, and an unpublished page would be published.
        bool publish = page.Published && !page.Edited;

        var set = new List<string>();
        foreach ((string alias, _, string innerName, bool hasValue, string? value) in unset)
        {
            // Saved envelopes record the wrapped Data Type, as the backoffice saves them.
            IPropertyType propertyType = page.Properties[alias]!.PropertyType;
            IDataType? optional = await dataTypeService.GetAsync(propertyType.DataTypeKey);
            IDataType? inner = optional?.ConfigurationObject is OptionalityConfiguration { InnerDataTypeKey: Guid innerKey }
                ? await dataTypeService.GetAsync(innerKey)
                : null;
            string editor = InnerDataTypes.Single(d => d.Name == innerName).Editor;
            if (inner?.EditorAlias != editor)
            {
                logger.LogWarning(
                    "Didn't set the Optionality demo page's {Alias}: its Data Type, \"{DataType}\", doesn't wrap a Data Type using {Editor}",
                    alias,
                    optional?.Name,
                    editor);
                continue;
            }

            var envelope = new JsonObject { ["hasValue"] = hasValue, ["value"] = JsonValue.Create(value), ["dataType"] = inner.Key };
            page.SetValue(alias, envelope.ToJsonString());
            set.Add(alias);
        }

        if (set.Count == 0)
        {
            return;
        }

        string properties = string.Join(", ", set);
        OperationResult saved = contentService.Save(page);
        if (!saved.Success)
        {
            logger.LogWarning("Couldn't save the Optionality demo page's {Properties}: {Result}", properties, saved.Result);
            return;
        }

        if (!publish)
        {
            logger.LogInformation(
                "Set the Optionality demo page's {Properties}, but didn't publish them, as the page has unpublished changes or isn't published",
                properties);
            return;
        }

        PublishResult published = contentService.Publish(page, ["*"]);
        if (!published.Success)
        {
            logger.LogWarning("Saved the Optionality demo page's {Properties}, but couldn't publish them: {Result}", properties, published.Result);
            return;
        }

        logger.LogInformation("Set and published the Optionality demo page's {Properties}", properties);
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
