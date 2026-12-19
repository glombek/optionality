using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Editors;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Infrastructure.Serialization;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>
/// Wrapped Tags, Dropdown, Checkbox list and Radiobox, with Umbraco's own value editors: what the backoffice
/// sends (an array of strings, or a string for a Radiobox) is stored the way the wrapped editor stores it, read back for the
/// editor, and, for Tags, reported to Umbraco's tag store with the wrapped Data Type's group and
/// storage type, only while "Has value" is on.
/// </summary>
public class OptionalityDataValueEditorListTests
{
    private static readonly Guid InnerKey = Guid.NewGuid();
    private static readonly Guid OuterKey = Guid.NewGuid();
    private static readonly OptionalityConfiguration Configuration = new() { InnerDataTypeKey = InnerKey };

    private static readonly IJsonSerializer Json = new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory());

    private readonly IShortStringHelper _shortStringHelper = Substitute.For<IShortStringHelper>();
    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();
    private readonly IIOHelper _ioHelper = Substitute.For<IIOHelper>();
    private readonly IDataValueEditorFactory _valueEditorFactory;

    public OptionalityDataValueEditorListTests()
    {
        _shortStringHelper.CleanStringForSafeAlias(Arg.Any<string>()).Returns(call => call.Arg<string>());
        ServiceProvider services = new ServiceCollection()
            .AddSingleton(_shortStringHelper)
            .AddSingleton(Json)
            .AddSingleton(_ioHelper)
            .AddSingleton(_dataTypeService)
            .AddSingleton(Substitute.For<IIdKeyMap>())
            .AddSingleton(Substitute.For<ILocalizedTextService>())
            .BuildServiceProvider();
        _valueEditorFactory = new DataValueEditorFactory(services);
    }

    private OptionalityDataValueEditor CreateEditor(IDataEditor innerEditor, object innerConfiguration)
    {
        IDataType innerDataType = Substitute.For<IDataType>();
        innerDataType.Id.Returns(31);
        innerDataType.Key.Returns(InnerKey);
        innerDataType.HasIdentity.Returns(true);
        innerDataType.Editor.Returns(innerEditor);
        innerDataType.EditorAlias.Returns(innerEditor.Alias);
        innerDataType.DatabaseType.Returns(ValueStorageType.Ntext);
        innerDataType.ConfigurationObject.Returns(innerConfiguration);
        _dataTypeService.GetAsync(InnerKey).Returns(innerDataType);
        // Umbraco 17's Tags editor looks its configuration up by id, with a method later versions don't have.
        typeof(IDataTypeService).GetMethod("GetDataType", [typeof(int)])?.Invoke(_dataTypeService, [31]).Returns(innerDataType);

        IDataType outerDataType = Substitute.For<IDataType>();
        outerDataType.Key.Returns(OuterKey);
        outerDataType.ConfigurationObject.Returns(Configuration);
        outerDataType.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        _dataTypeService.GetAsync(OuterKey).Returns(outerDataType);

        return new OptionalityDataValueEditor(
            _shortStringHelper,
            Json,
            _ioHelper,
            new DataEditorAttribute(Constants.PropertyEditors.OptionalityAlias) { ValueType = ValueTypes.Json },
            _dataTypeService);
    }

    private OptionalityDataValueEditor TagsEditor(TagsStorageType storageType = TagsStorageType.Json) =>
        CreateEditor(
#if UMBRACO_19_OR_GREATER
            new TagsPropertyEditor(_valueEditorFactory, _ioHelper),
#else
            new TagsPropertyEditor(_valueEditorFactory, _ioHelper, Substitute.For<ITagPropertyIndexValueFactory>()),
#endif
            new TagConfiguration { Group = "coffee", StorageType = storageType });

    private OptionalityDataValueEditor DropdownEditor(bool multiple) =>
        CreateEditor(
            new DropDownFlexiblePropertyEditor(_valueEditorFactory, _ioHelper, Substitute.For<IConfigurationEditorJsonSerializer>()),
            new DropDownFlexibleConfiguration { Multiple = multiple, Items = ["Light", "Medium", "Dark"] });

    private OptionalityDataValueEditor CheckboxListEditor() =>
        CreateEditor(
            new CheckBoxListPropertyEditor(_valueEditorFactory, _ioHelper, Substitute.For<IConfigurationEditorJsonSerializer>()),
            new ValueListConfiguration { Items = ["Espresso", "Filter", "Cold brew"] });

    private OptionalityDataValueEditor RadioboxEditor() =>
        CreateEditor(
            new RadioButtonsPropertyEditor(_valueEditorFactory, _ioHelper, Substitute.For<IConfigurationEditorJsonSerializer>()),
            new ValueListConfiguration { Items = ["Whole bean", "Ground"] });

    /// <summary>What the Management API hands a value editor for the property: its JSON, read with Umbraco's serializer.</summary>
    private static ContentPropertyData EditorValue(string json) => new(Json.Deserialize<object>(json), Configuration);

    private static JsonObject Parse(object? stored) => JsonNode.Parse((string)stored!)!.AsObject();

    private object? ToEditor(OptionalityDataValueEditor editor, object? stored)
    {
        var propertyType = new PropertyType(_shortStringHelper, Constants.PropertyEditors.OptionalityAlias, ValueStorageType.Ntext, "list")
        {
            DataTypeKey = OuterKey,
        };
        var property = new Property(propertyType);
        property.SetValue(stored);
        return editor.ToEditor(property);
    }

    // Tags

    [Fact]
    public void Tags_AreStoredAsTheWrappedDataTypeStoresThem()
    {
        object? stored = TagsEditor().FromEditor(EditorValue("""{"hasValue":true,"value":["espresso"," single origin "]}"""), null);

        JsonObject envelope = Parse(stored);
        Assert.True(envelope["hasValue"]!.GetValue<bool>());
        Assert.Equal("""["espresso","single origin"]""", envelope["value"]!.GetValue<string>());
    }

    [Fact]
    public void Tags_StoredAsCsv_AreStoredAsCsv()
    {
        object? stored = TagsEditor(TagsStorageType.Csv).FromEditor(EditorValue("""{"hasValue":true,"value":["espresso","single origin"]}"""), null);

        Assert.Equal("espresso,single origin", Parse(stored)["value"]!.GetValue<string>());
    }

    [Fact]
    public void Tags_SetToNothing_StoresNoValue()
    {
        object? stored = TagsEditor().FromEditor(EditorValue("""{"hasValue":true,"value":[]}"""), null);

        JsonObject envelope = Parse(stored);
        Assert.True(envelope["hasValue"]!.GetValue<bool>());
        Assert.Null(envelope["value"]);
    }

    [Fact]
    public void Tags_NotSet_KeepsTheTagsAsADraft()
    {
        object? stored = TagsEditor().FromEditor(EditorValue("""{"hasValue":false,"value":["espresso"]}"""), null);

        JsonObject envelope = Parse(stored);
        Assert.False(envelope["hasValue"]!.GetValue<bool>());
        Assert.Equal("""["espresso"]""", envelope["value"]!.GetValue<string>());
    }

    [Fact]
    public void Tags_AreReadBackForTheEditor()
    {
        OptionalityDataValueEditor editor = TagsEditor();
        object? stored = editor.FromEditor(EditorValue("""{"hasValue":true,"value":["espresso","single origin"]}"""), null);

        var value = Assert.IsType<Dictionary<string, object?>>(ToEditor(editor, stored));
        Assert.Equal(true, value["hasValue"]);
        Assert.Equal(["espresso", "single origin"], Assert.IsAssignableFrom<IEnumerable<string>>(value["value"]));
    }

    [Fact]
    public void Tags_StoredAsCsv_AreReadBackForTheEditor()
    {
        OptionalityDataValueEditor editor = TagsEditor(TagsStorageType.Csv);
        object? stored = editor.FromEditor(EditorValue("""{"hasValue":true,"value":["espresso","single origin"]}"""), null);

        var value = Assert.IsType<Dictionary<string, object?>>(ToEditor(editor, stored));
        Assert.Equal(true, value["hasValue"]);
        Assert.Equal(["espresso", "single origin"], Assert.IsAssignableFrom<IEnumerable<string>>(value["value"]));
    }

    [Fact]
    public void Tags_AreReportedWithTheWrappedDataTypesGroup_OnlyWhenSet()
    {
        OptionalityDataValueEditor editor = TagsEditor();
        object? set = editor.FromEditor(EditorValue("""{"hasValue":true,"value":["espresso","single origin"]}"""), null);
        object? notSet = editor.FromEditor(EditorValue("""{"hasValue":false,"value":["espresso","single origin"]}"""), null);

        ITag[] tags = editor.GetTags(set, Configuration, 1).ToArray();
        Assert.Equal(["espresso", "single origin"], tags.Select(t => t.Text));
        Assert.All(tags, t => Assert.Equal("coffee", t.Group));
        Assert.All(tags, t => Assert.Equal(1, t.LanguageId));
        Assert.Empty(editor.GetTags(notSet, Configuration, null));
        Assert.Empty(editor.GetTags(SetToNothing(editor), Configuration, null));
    }

    [Fact]
    public void Tags_StoredAsCsv_AreReported()
    {
        OptionalityDataValueEditor editor = TagsEditor(TagsStorageType.Csv);
        object? set = editor.FromEditor(EditorValue("""{"hasValue":true,"value":["espresso","single origin"]}"""), null);

        Assert.Equal(["espresso", "single origin"], editor.GetTags(set, Configuration, null).Select(t => t.Text));
    }

    private static object? SetToNothing(OptionalityDataValueEditor editor) =>
        editor.FromEditor(EditorValue("""{"hasValue":true,"value":[]}"""), null);

    // Dropdown and Checkbox list

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dropdown_StoresTheSelectedOptions(bool multiple)
    {
        object? stored = DropdownEditor(multiple).FromEditor(EditorValue("""{"hasValue":true,"value":["Medium"]}"""), null);

        Assert.Equal("""["Medium"]""", Parse(stored)["value"]!.GetValue<string>());
    }

    [Fact]
    public void Dropdown_SetToNothing_StoresNoValue()
    {
        object? stored = DropdownEditor(multiple: false).FromEditor(EditorValue("""{"hasValue":true,"value":[]}"""), null);

        JsonObject envelope = Parse(stored);
        Assert.True(envelope["hasValue"]!.GetValue<bool>());
        Assert.Null(envelope["value"]);
    }

    [Fact]
    public void Dropdown_IsReadBackForTheEditor()
    {
        OptionalityDataValueEditor editor = DropdownEditor(multiple: true);
        object? stored = editor.FromEditor(EditorValue("""{"hasValue":true,"value":["Light","Dark"]}"""), null);

        var value = Assert.IsType<Dictionary<string, object?>>(ToEditor(editor, stored));
        Assert.Equal(["Light", "Dark"], Assert.IsAssignableFrom<IEnumerable<string>>(value["value"]));
    }

    [Fact]
    public void CheckboxList_StoresAndReadsBackTheCheckedOptions()
    {
        OptionalityDataValueEditor editor = CheckboxListEditor();
        object? stored = editor.FromEditor(EditorValue("""{"hasValue":true,"value":["Espresso","Cold brew"]}"""), null);

        Assert.Equal("""["Espresso","Cold brew"]""", Parse(stored)["value"]!.GetValue<string>());
        var value = Assert.IsType<Dictionary<string, object?>>(ToEditor(editor, stored));
        Assert.Equal(["Espresso", "Cold brew"], Assert.IsAssignableFrom<IEnumerable<string>>(value["value"]));
    }

    // Radiobox

    [Fact]
    public void Radiobox_StoresAndReadsBackTheSelectedOption()
    {
        OptionalityDataValueEditor editor = RadioboxEditor();
        object? stored = editor.FromEditor(EditorValue("""{"hasValue":true,"value":"Ground"}"""), null);

        JsonObject envelope = Parse(stored);
        Assert.True(envelope["hasValue"]!.GetValue<bool>());
        Assert.Equal("Ground", envelope["value"]!.GetValue<string>());
        var value = Assert.IsType<Dictionary<string, object?>>(ToEditor(editor, stored));
        Assert.Equal(true, value["hasValue"]);
        Assert.Equal("Ground", value["value"]);
    }

    [Fact]
    public void Radiobox_NotSet_KeepsTheOptionAsADraft()
    {
        OptionalityDataValueEditor editor = RadioboxEditor();
        object? stored = editor.FromEditor(EditorValue("""{"hasValue":false,"value":"Whole bean"}"""), null);

        JsonObject envelope = Parse(stored);
        Assert.False(envelope["hasValue"]!.GetValue<bool>());
        Assert.Equal("Whole bean", envelope["value"]!.GetValue<string>());
        var value = Assert.IsType<Dictionary<string, object?>>(ToEditor(editor, stored));
        Assert.Equal(false, value["hasValue"]);
        Assert.Equal("Whole bean", value["value"]);
    }
}
