using System.Text.Json.Nodes;
using NSubstitute;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Editors;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

public class OptionalityDataValueEditorTests
{
    private static readonly Guid InnerKey = Guid.NewGuid();
    private static readonly Guid OuterKey = Guid.NewGuid();
    private static readonly Guid PickedKey = Guid.NewGuid();
    private static readonly OptionalityConfiguration Configuration = new() { InnerDataTypeKey = InnerKey };

    private readonly IShortStringHelper _shortStringHelper = Substitute.For<IShortStringHelper>();
    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();

    /// <summary>A wrapped editor that, like Umbraco's pickers, stores something other than what the
    /// editor sends (a UDI for a key) and reports what it picks as a reference.</summary>
    private sealed class PickerLikeEditor(IShortStringHelper shortStringHelper, string valueType)
        : DataValueEditor(shortStringHelper, Substitute.For<IJsonSerializer>(), Substitute.For<IIOHelper>(), new DataEditorAttribute("Test.Picker") { ValueType = valueType }),
            IDataValueReference, IDataValueTags
    {
        public object? LastCurrentValue { get; private set; }

        public object? LastEditorValue { get; private set; }

        public override object? FromEditor(ContentPropertyData editorValue, object? currentValue)
        {
            LastCurrentValue = currentValue;
            LastEditorValue = editorValue.Value;
            return editorValue.Value switch
            {
                string key => $"umb://document/{Guid.Parse(key):N}",
                JsonArray links => links.Select(l => new JsonObject { ["url"] = l!["url"]!.GetValue<string>(), ["udi"] = null }).Aggregate(new JsonArray(), (a, o) => { a.Add(o); return a; }).ToJsonString(),
                _ => editorValue.Value,
            };
        }

        public override object? ToEditor(IProperty property, string? culture = null, string? segment = null) =>
            property.GetValue(culture, segment) is string udi && UdiParser.TryParse(udi, out GuidUdi? guidUdi) ? guidUdi.Guid.ToString() : property.GetValue(culture, segment);

        public IEnumerable<UmbracoEntityReference> GetReferences(object? value) =>
            value is string udi && UdiParser.TryParse(udi, out Udi? parsed) ? [new UmbracoEntityReference(parsed)] : [];

        public IEnumerable<string> GetAutomaticRelationTypesAliases() => [Umbraco.Cms.Core.Constants.Conventions.RelationTypes.RelatedDocumentAlias];

        public IEnumerable<ITag> GetTags(object? value, object? dataTypeConfiguration, int? languageId) =>
            value is string text ? [new Tag { Text = text, Group = "test" }] : [];
    }

    private PickerLikeEditor _inner = null!;

    private OptionalityDataValueEditor CreateEditor(string innerValueType = ValueTypes.String)
    {
        _inner = new PickerLikeEditor(_shortStringHelper, innerValueType);

        IDataEditor innerDataEditor = Substitute.For<IDataEditor>();
        innerDataEditor.GetValueEditor(Arg.Any<object?>()).Returns(_inner);
        IDataType innerDataType = Substitute.For<IDataType>();
        innerDataType.Key.Returns(InnerKey);
        innerDataType.Editor.Returns(innerDataEditor);
        innerDataType.EditorAlias.Returns("Test.Picker");
        _dataTypeService.GetAsync(InnerKey).Returns(innerDataType);

        IDataType outerDataType = Substitute.For<IDataType>();
        outerDataType.Key.Returns(OuterKey);
        outerDataType.ConfigurationObject.Returns(Configuration);
        outerDataType.EditorAlias.Returns(Constants_.Alias);
        _dataTypeService.GetAsync(OuterKey).Returns(outerDataType);

        return new OptionalityDataValueEditor(
            _shortStringHelper,
            Substitute.For<IJsonSerializer>(),
            Substitute.For<IIOHelper>(),
            new DataEditorAttribute(Constants_.Alias) { ValueType = ValueTypes.Json },
            _dataTypeService);
    }

    private static class Constants_
    {
        public const string Alias = Umbraco.Community.Optionality.Constants.PropertyEditors.OptionalityAlias;
    }

    private static JsonObject Parse(object? stored) => JsonNode.Parse((string)stored!)!.AsObject();

    private static ContentPropertyData EditorValue(bool hasValue, JsonNode? value) =>
        new(new JsonObject { ["hasValue"] = hasValue, ["value"] = value }, Configuration);

    [Fact]
    public void FromEditor_StoresTheWrappedEditorsValueAndTheWrappedDataType()
    {
        var editor = CreateEditor();

        object? stored = editor.FromEditor(EditorValue(true, PickedKey.ToString()), null);

        JsonObject envelope = Parse(stored);
        Assert.True(envelope["hasValue"]!.GetValue<bool>());
        Assert.Equal($"umb://document/{PickedKey:N}", envelope["value"]!.GetValue<string>());
        Assert.Equal(InnerKey, envelope["dataType"]!.GetValue<Guid>());
    }

    [Fact]
    public void FromEditor_KeepsAnUnsetValueSoItCanBeRestored()
    {
        var editor = CreateEditor();

        JsonObject envelope = Parse(editor.FromEditor(EditorValue(false, PickedKey.ToString()), null));

        Assert.False(envelope["hasValue"]!.GetValue<bool>());
        Assert.Equal($"umb://document/{PickedKey:N}", envelope["value"]!.GetValue<string>());
    }

    [Fact]
    public void FromEditor_JsonValuedEditors_StoreJsonRatherThanAStringOfJson()
    {
        var editor = CreateEditor(ValueTypes.Json);
        var links = new JsonArray(new JsonObject { ["url"] = "https://umbraco.com", ["name"] = "Umbraco" });

        JsonObject envelope = Parse(editor.FromEditor(EditorValue(true, links), null));

        JsonArray stored = Assert.IsType<JsonArray>(envelope["value"]);
        Assert.Equal("https://umbraco.com", stored[0]!["url"]!.GetValue<string>());
        Assert.False(stored[0]!.AsObject().ContainsKey("name"));
    }

    [Fact]
    public void FromEditor_PassesTheCurrentInnerValueToTheWrappedEditor()
    {
        var editor = CreateEditor();
        string current = """{"hasValue":true,"value":"umb://document/abc","dataType":"00000000-0000-0000-0000-000000000000"}""";

        editor.FromEditor(EditorValue(true, PickedKey.ToString()), current);

        Assert.Equal("umb://document/abc", _inner.LastCurrentValue);
    }

    [Fact]
    public void FromEditor_AcceptsTheEnvelopeAsText()
    {
        var editor = CreateEditor();
        var value = new ContentPropertyData($$"""{"hasValue":true,"value":"{{PickedKey}}"}""", Configuration);

        Assert.Equal($"umb://document/{PickedKey:N}", Parse(editor.FromEditor(value, null))["value"]!.GetValue<string>());
    }

    [Fact]
    public void ToEditor_GivesTheEditorTheWrappedEditorsValue()
    {
        var editor = CreateEditor();
        IDataType outer = _dataTypeService.GetAsync(OuterKey).GetAwaiter().GetResult()!;
        var property = new Property(new PropertyType(_shortStringHelper, outer, "picker") { DataTypeKey = OuterKey });
        property.SetValue($$"""{"hasValue":true,"value":"umb://document/{{PickedKey:N}}","dataType":"{{InnerKey}}"}""");

        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));

        Assert.Equal(true, value["hasValue"]);
        Assert.Equal(PickedKey.ToString(), value["value"]);
    }

    [Fact]
    public void GetReferences_ComeFromTheWrappedEditor_OnlyWhenTheValueIsSet()
    {
        var editor = CreateEditor();
        string set = $$"""{"hasValue":true,"value":"umb://document/{{PickedKey:N}}","dataType":"{{InnerKey}}"}""";
        string unset = $$"""{"hasValue":false,"value":"umb://document/{{PickedKey:N}}","dataType":"{{InnerKey}}"}""";

        UmbracoEntityReference reference = Assert.Single(editor.GetReferences(set));
        Assert.Equal(PickedKey, ((GuidUdi)reference.Udi).Guid);
        Assert.Empty(editor.GetReferences(unset));
    }

    [Fact]
    public void GetReferences_WithoutARecordedDataType_FindsNone()
    {
        // Umbraco asks for references with no configuration, so a value that doesn't record its
        // wrapped Data Type (saved before this change, or written directly) can't be resolved.
        var editor = CreateEditor();

        Assert.Empty(editor.GetReferences($$"""{"hasValue":true,"value":"umb://document/{{PickedKey:N}}"}"""));
    }

    [Fact]
    public void GetTags_ComeFromTheWrappedEditor_OnlyWhenTheValueIsSet()
    {
        var editor = CreateEditor();

        Assert.Equal("blue", Assert.Single(editor.GetTags("""{"hasValue":true,"value":"blue"}""", Configuration, null)).Text);
        Assert.Empty(editor.GetTags("""{"hasValue":false,"value":"blue"}""", Configuration, null));
    }

    [Fact]
    public void WithoutAWrappedDataType_TheEditorsValueIsStoredAsIs()
    {
        var editor = CreateEditor();
        var value = new ContentPropertyData(new JsonObject { ["hasValue"] = true, ["value"] = "anything" }, new OptionalityConfiguration());

        JsonObject envelope = Parse(editor.FromEditor(value, null));

        Assert.Equal("anything", envelope["value"]!.GetValue<string>());
        Assert.False(envelope.ContainsKey("dataType"));
    }

    [Fact]
    public void FromEditor_NoValue_StoresNothing()
    {
        Assert.Null(CreateEditor().FromEditor(new ContentPropertyData(null, Configuration), null));
    }

    [Theory]
    [InlineData("Some text", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("[\"umb://document/abc\"]", true)]
    [InlineData("{\"markup\":\"<p>Hi</p>\"}", true)]
    public void ReadStored_AValueSavedBeforeSwitchingToOptionality_IsReadAsIs(string stored, bool expectedHasValue)
    {
        (bool hasValue, object? value) = OptionalityDataValueEditor.ReadStored(stored);

        Assert.Equal(expectedHasValue, hasValue);
        Assert.Equal(stored, value);
    }

    [Fact]
    public void ReadStored_ScalarsSavedBeforeSwitching_AreSet()
    {
        Assert.Equal((true, (object?)42), OptionalityDataValueEditor.ReadStored(42));
        Assert.Equal((true, (object?)1.5m), OptionalityDataValueEditor.ReadStored(1.5m));
        Assert.Equal((false, (object?)null), OptionalityDataValueEditor.ReadStored(null));
    }

    [Fact]
    public void ReadStored_AnEnvelope_IsStillReadAsAnEnvelope()
    {
        Assert.Equal((false, (object?)"draft"), OptionalityDataValueEditor.ReadStored("""{"hasValue":false,"value":"draft"}"""));
        Assert.Equal((true, (object?)"[1,2]"), OptionalityDataValueEditor.ReadStored("""{"hasValue":true,"value":[1,2]}"""));
    }

    [Fact]
    public void ToEditor_AValueSavedBeforeSwitching_IsShownAsSet()
    {
        var editor = CreateEditor();
        IDataType outer = _dataTypeService.GetAsync(OuterKey).GetAwaiter().GetResult()!;
        var property = new Property(new PropertyType(_shortStringHelper, outer, "picker") { DataTypeKey = OuterKey });
        property.SetValue($"umb://document/{PickedKey:N}");

        var value = Assert.IsType<Dictionary<string, object?>>(editor.ToEditor(property));

        Assert.Equal(true, value["hasValue"]);
        Assert.Equal(PickedKey.ToString(), value["value"]);
    }

    [Fact]
    public void FromEditor_APlainValue_IsStoredAsSet()
    {
        var editor = CreateEditor();

        JsonObject envelope = Parse(editor.FromEditor(new ContentPropertyData(PickedKey.ToString(), Configuration), null));

        Assert.True(envelope["hasValue"]!.GetValue<bool>());
        Assert.Equal($"umb://document/{PickedKey:N}", envelope["value"]!.GetValue<string>());
    }

    [Fact]
    public void FromEditor_WholeNumbersReachTheWrappedEditorAsWholeNumbers()
    {
        var editor = CreateEditor();
        object? received = null;
        var capture = new ContentPropertyData(new JsonObject { ["hasValue"] = true, ["value"] = 42 }, Configuration);

        editor.FromEditor(capture, null);
        received = _inner.LastEditorValue;

        Assert.IsType<long>(received);
    }
}
