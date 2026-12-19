using System.Collections;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.ValueConverters;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.Serialization;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;
using UmbracoAliases = Umbraco.Cms.Core.Constants.PropertyEditors.Aliases;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>
/// Wrapped Tags, Dropdown, Checkbox list and Radiobox, read with Umbraco's own converters. The stored
/// values are what the backoffice saved for these editors in the Demo, so these check that each
/// converter accepts the inner value the way Optionality hands it on, and the types from the README's
/// table (#10): Tags, Checkbox list and a multiple Dropdown are <c>IEnumerable&lt;string&gt;?</c>
/// (empty when set to nothing), a single Dropdown is <c>string?</c> (<c>""</c> when set to nothing),
/// and a Radiobox is an <c>Optional&lt;string&gt;</c> (holding <c>null</c> when set to nothing).
/// </summary>
public class OptionalityValueConverterListTests
{
    private static readonly Guid InnerKey = Guid.NewGuid();
    private const int InnerId = 31;

    private const string SetToNothing = """{"hasValue":true,"value":null}""";

    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();
    private readonly IPublishedContentTypeFactory _contentTypeFactory = Substitute.For<IPublishedContentTypeFactory>();
    private readonly IPublishedElement _owner = Substitute.For<IPublishedElement>();
    private readonly IJsonSerializer _json = new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory());

    private (OptionalityValueConverter Converter, IPublishedPropertyType Outer) Create(string editorAlias, object configuration, IPropertyValueConverter inner)
    {
        IDataType innerDataType = Substitute.For<IDataType>();
        innerDataType.Id.Returns(InnerId);
        innerDataType.Key.Returns(InnerKey);
        _dataTypeService.GetAsync(InnerKey).Returns(innerDataType);
        InnerPropertyTypes.Setup(_contentTypeFactory, InnerId, editorAlias, configuration, [], inner);

        var outer = Substitute.For<IPublishedPropertyType>();
        outer.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        outer.Alias.Returns("list");
        outer.ContentType.Returns(Substitute.For<IPublishedContentType>());
        outer.Variations.Returns(ContentVariation.Nothing);
        outer.DataType.Returns(new PublishedDataType(
            10,
            Constants.PropertyEditors.OptionalityAlias,
            "Umbraco.Community.Optionality.PropertyEditorUi",
            new Lazy<object?>(() => new OptionalityConfiguration { InnerDataTypeKey = InnerKey })));

        return (TestConverters.Create(_dataTypeService, _contentTypeFactory), outer);
    }

    private object? Convert((OptionalityValueConverter Converter, IPublishedPropertyType Outer) property, string stored)
    {
        object? inter = property.Converter.ConvertSourceToIntermediate(_owner, property.Outer, stored, false);
        return property.Converter.ConvertIntermediateToObject(_owner, property.Outer, PropertyCacheLevel.Element, inter, false);
    }

    private object? ConvertForDeliveryApi((OptionalityValueConverter Converter, IPublishedPropertyType Outer) property, string stored)
    {
        object? inter = property.Converter.ConvertSourceToIntermediate(_owner, property.Outer, stored, false);
        return property.Converter.ConvertIntermediateToDeliveryApiObject(_owner, property.Outer, PropertyCacheLevel.Element, inter, false, false);
    }

    private static void AssertNotSet((OptionalityValueConverter, IPublishedPropertyType) property, Func<(OptionalityValueConverter, IPublishedPropertyType), object?> convert) =>
        Assert.Null(convert(property));

    // Tags

    private (OptionalityValueConverter, IPublishedPropertyType) TagsProperty(TagsStorageType storageType = TagsStorageType.Json) =>
        Create(UmbracoAliases.Tags, new TagConfiguration { Group = "coffee", StorageType = storageType }, new TagsValueConverter(_json));

    // The Tags editor's value type is Text, so its JSON is stored as text inside the envelope.
    private const string TwoTags = """{"hasValue":true,"value":"[\"espresso\",\"single origin\"]","dataType":"5d0ff4a1-46c7-4a68-8e3c-1b39cd6ad56c"}""";
    private const string TwoCsvTags = """{"hasValue":true,"value":"espresso,single origin"}""";
    private const string TagsNotSet = """{"hasValue":false,"value":"[\"espresso\"]"}""";

    [Fact]
    public void Tags_IsANullableListOfStrings()
    {
        var (converter, outer) = TagsProperty();

        Assert.Equal(typeof(IEnumerable<string>), converter.GetPropertyValueType(outer));
        Assert.Equal(typeof(IEnumerable<string>), converter.GetDeliveryApiPropertyValueType(outer));
    }

    [Fact]
    public void Tags_Set_GivesTheTags()
    {
        var property = TagsProperty();

        Assert.Equal(["espresso", "single origin"], Assert.IsAssignableFrom<IEnumerable<string>>(Convert(property, TwoTags)));
        Assert.Equal(["espresso", "single origin"], Assert.IsAssignableFrom<IEnumerable<string>>(ConvertForDeliveryApi(property, TwoTags)));
    }

    [Fact]
    public void Tags_StoredAsCsv_GivesTheTags()
    {
        var property = TagsProperty(TagsStorageType.Csv);

        Assert.Equal(["espresso", "single origin"], Assert.IsAssignableFrom<IEnumerable<string>>(Convert(property, TwoCsvTags)));
    }

    [Fact]
    public void Tags_SetToNothing_IsAnEmptyList()
    {
        var property = TagsProperty();

        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<string>>(Convert(property, SetToNothing)));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<string>>(ConvertForDeliveryApi(property, SetToNothing)));
    }

    [Fact]
    public void Tags_NotSet_IsNull()
    {
        var property = TagsProperty();

        AssertNotSet(property, p => Convert(p, TagsNotSet));
        AssertNotSet(property, p => ConvertForDeliveryApi(p, TagsNotSet));
    }

    // Dropdown

    private (OptionalityValueConverter, IPublishedPropertyType) DropdownProperty(bool multiple) =>
#if UMBRACO_19_OR_GREATER
        // Umbraco 19 has a separate editor for a single Dropdown.
        !multiple
            ? Create(
                UmbracoAliases.SingleDropDown,
                new DropDownFlexibleConfiguration { Items = ["Light", "Medium", "Dark"] },
                new SingleDropDownPropertyValueConverter(_json))
            :
#endif
        Create(
            UmbracoAliases.DropDownListFlexible,
            new DropDownFlexibleConfiguration { Multiple = multiple, Items = ["Light", "Medium", "Dark"] },
            new FlexibleDropdownPropertyValueConverter(_json));

    // A Dropdown stores a JSON array of the selected options as text, whether or not it's multiple.
    private const string Medium = """{"hasValue":true,"value":"[\"Medium\"]"}""";
    private const string LightAndDark = """{"hasValue":true,"value":"[\"Light\",\"Dark\"]"}""";
    private const string DropdownNotSet = """{"hasValue":false,"value":"[\"Medium\"]"}""";

    [Fact]
    public void Dropdown_IsANullableString()
    {
        var (converter, outer) = DropdownProperty(multiple: false);

        Assert.Equal(typeof(string), converter.GetPropertyValueType(outer));
        Assert.Equal(typeof(string), converter.GetDeliveryApiPropertyValueType(outer));
    }

    [Fact]
    public void Dropdown_Set_GivesTheOption()
    {
        var property = DropdownProperty(multiple: false);

        Assert.Equal("Medium", Convert(property, Medium));
        Assert.Equal("Medium", ConvertForDeliveryApi(property, Medium));
    }

    [Fact]
    public void Dropdown_SetToNothing_IsEmptyText()
    {
        var property = DropdownProperty(multiple: false);

        Assert.Equal(string.Empty, Convert(property, SetToNothing));
        Assert.Equal(string.Empty, ConvertForDeliveryApi(property, SetToNothing));
    }

    [Fact]
    public void Dropdown_NotSet_IsNull()
    {
        var property = DropdownProperty(multiple: false);

        AssertNotSet(property, p => Convert(p, DropdownNotSet));
        AssertNotSet(property, p => ConvertForDeliveryApi(p, DropdownNotSet));
    }

    [Fact]
    public void Dropdown_WithAnOptionNoLongerInTheDataType_StillGivesIt()
    {
        // Umbraco's converter doesn't check the options, so a removed option is still the value, as unwrapped.
        var property = DropdownProperty(multiple: false);

        Assert.Equal("Extra dark", Convert(property, """{"hasValue":true,"value":"[\"Extra dark\"]"}"""));
    }

    [Fact]
    public void MultipleDropdown_IsANullableListOfStrings()
    {
        var (converter, outer) = DropdownProperty(multiple: true);

        Assert.Equal(typeof(IEnumerable<string>), converter.GetPropertyValueType(outer));
        Assert.Equal(typeof(IEnumerable<string>), converter.GetDeliveryApiPropertyValueType(outer));
    }

    [Fact]
    public void MultipleDropdown_Set_GivesTheOptions()
    {
        var property = DropdownProperty(multiple: true);

        Assert.Equal(["Light", "Dark"], Assert.IsAssignableFrom<IEnumerable<string>>(Convert(property, LightAndDark)));
        Assert.Equal(["Light", "Dark"], Assert.IsAssignableFrom<IEnumerable<string>>(ConvertForDeliveryApi(property, LightAndDark)));
    }

    [Fact]
    public void MultipleDropdown_SetToNothing_IsAnEmptyList()
    {
        var property = DropdownProperty(multiple: true);

        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<string>>(Convert(property, SetToNothing)));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable>(ConvertForDeliveryApi(property, SetToNothing)));
    }

    [Fact]
    public void MultipleDropdown_NotSet_IsNull()
    {
        var property = DropdownProperty(multiple: true);

        AssertNotSet(property, p => Convert(p, DropdownNotSet));
        AssertNotSet(property, p => ConvertForDeliveryApi(p, DropdownNotSet));
    }

    // Checkbox list

    private (OptionalityValueConverter, IPublishedPropertyType) CheckboxListProperty() =>
        Create(
            UmbracoAliases.CheckBoxList,
            new ValueListConfiguration { Items = ["Espresso", "Filter", "Cold brew"] },
            new CheckboxListValueConverter(_json));

    private const string TwoMethods = """{"hasValue":true,"value":"[\"Espresso\",\"Cold brew\"]"}""";
    private const string CheckboxListNotSet = """{"hasValue":false,"value":"[\"Espresso\"]"}""";

    [Fact]
    public void CheckboxList_IsANullableListOfStrings()
    {
        var (converter, outer) = CheckboxListProperty();

        Assert.Equal(typeof(IEnumerable<string>), converter.GetPropertyValueType(outer));
        Assert.Equal(typeof(IEnumerable<string>), converter.GetDeliveryApiPropertyValueType(outer));
    }

    [Fact]
    public void CheckboxList_Set_GivesTheOptions()
    {
        var property = CheckboxListProperty();

        Assert.Equal(["Espresso", "Cold brew"], Assert.IsAssignableFrom<IEnumerable<string>>(Convert(property, TwoMethods)));
        Assert.Equal(["Espresso", "Cold brew"], Assert.IsAssignableFrom<IEnumerable<string>>(ConvertForDeliveryApi(property, TwoMethods)));
    }

    [Fact]
    public void CheckboxList_SetToNothing_IsAnEmptyList()
    {
        var property = CheckboxListProperty();

        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<string>>(Convert(property, SetToNothing)));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<string>>(ConvertForDeliveryApi(property, SetToNothing)));
    }

    [Fact]
    public void CheckboxList_NotSet_IsNull()
    {
        var property = CheckboxListProperty();

        AssertNotSet(property, p => Convert(p, CheckboxListNotSet));
        AssertNotSet(property, p => ConvertForDeliveryApi(p, CheckboxListNotSet));
    }

    // Radiobox

    private (OptionalityValueConverter, IPublishedPropertyType) RadioboxProperty() =>
        Create(
            UmbracoAliases.RadioButtonList,
            new ValueListConfiguration { Items = ["Whole bean", "Ground"] },
            new RadioButtonListValueConverter());

    [Fact]
    public void Radiobox_IsAnOptionalString()
    {
        var (converter, outer) = RadioboxProperty();

        Assert.Equal(typeof(Optional<string>), converter.GetPropertyValueType(outer));
        Assert.Equal(typeof(OptionalityDeliveryApiValue), converter.GetDeliveryApiPropertyValueType(outer));
    }

    [Fact]
    public void Radiobox_Set_GivesTheOption()
    {
        var property = RadioboxProperty();
        const string ground = """{"hasValue":true,"value":"Ground"}""";

        Assert.Equal(new Optional<string>("Ground"), Convert(property, ground));
        Assert.Equal(new OptionalityDeliveryApiValue(true, "Ground"), ConvertForDeliveryApi(property, ground));
    }

    [Fact]
    public void Radiobox_SetToNothing_HoldsNull()
    {
        var property = RadioboxProperty();

        Assert.Equal(new Optional<string>(null), Convert(property, SetToNothing));
        Assert.Equal(new OptionalityDeliveryApiValue(true, null), ConvertForDeliveryApi(property, SetToNothing));
    }

    [Fact]
    public void Radiobox_NotSet_IsNull()
    {
        var property = RadioboxProperty();
        const string notSet = """{"hasValue":false,"value":"Ground"}""";

        AssertNotSet(property, p => Convert(p, notSet));
        AssertNotSet(property, p => ConvertForDeliveryApi(p, notSet));
    }
}
