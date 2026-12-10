using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.Optionality.PropertyEditors;
using Umbraco.Cms.Core.Models.Blocks;
using Umbraco.Cms.Core.Strings;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Umbraco.Community.Optionality.EmptyValues;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

public class OptionalityValueConverterTests
{
    private const string InnerEditorAlias = InnerPropertyTypes.InnerEditorAlias;
    private static readonly Guid InnerKey = Guid.NewGuid();
    private const int InnerId = 20;

    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();
    private readonly IPublishedContentTypeFactory _contentTypeFactory = Substitute.For<IPublishedContentTypeFactory>();
    private readonly IPublishedElement _owner = Substitute.For<IPublishedElement>();
    private readonly FakeInnerConverter _innerConverter = new();

    /// <summary>Stands in for the wrapped Data Type's converter: records the source it's given, and
    /// returns it prefixed (or throws, for "throw").</summary>
    private sealed class FakeInnerConverter : IPropertyValueConverter
    {
        public Type ValueType { get; set; } = typeof(string);

        public object? LastSource { get; private set; }

        public int SourceCalls { get; private set; }

        public bool IsConverter(IPublishedPropertyType propertyType) => propertyType.EditorAlias == InnerEditorAlias;

        public bool? IsValue(object? value, PropertyValueLevel level) => value is not null;

        public Type GetPropertyValueType(IPublishedPropertyType propertyType) => ValueType;

        public PropertyCacheLevel GetPropertyCacheLevel(IPublishedPropertyType propertyType) => PropertyCacheLevel.Elements;

        public object? ConvertSourceToIntermediate(IPublishedElement owner, IPublishedPropertyType propertyType, object? source, bool preview)
        {
            LastSource = source;
            SourceCalls++;
            return source;
        }

        public object? ConvertIntermediateToObject(IPublishedElement owner, IPublishedPropertyType propertyType, PropertyCacheLevel referenceCacheLevel, object? inter, bool preview) =>
            inter switch
            {
                null => null,
                "throw" => throw new InvalidOperationException("Can't read this"),
                _ when ValueType == typeof(string) => $"converted:{inter}",
                _ => inter,
            };
    }

    private (OptionalityValueConverter Converter, IPublishedPropertyType Outer) Create(bool innerExists = true, bool alwaysReturnOptional = false)
    {
        IDataType? innerDataType = null;
        if (innerExists)
        {
            innerDataType = Substitute.For<IDataType>();
            innerDataType.Id.Returns(InnerId);
            innerDataType.Key.Returns(InnerKey);
        }

        _dataTypeService.GetAsync(InnerKey).Returns(innerDataType);

        var contentType = Substitute.For<IPublishedContentType>();
        InnerPropertyTypes.Setup(_contentTypeFactory, InnerId, _innerConverter);

        var outer = Substitute.For<IPublishedPropertyType>();
        outer.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        outer.Alias.Returns("prop");
        outer.ContentType.Returns(contentType);
        outer.Variations.Returns(ContentVariation.Nothing);
        outer.DataType.Returns(new PublishedDataType(
            10,
            Constants.PropertyEditors.OptionalityAlias,
            "Umbraco.Community.Optionality.PropertyEditorUi",
            new Lazy<object?>(() => new OptionalityConfiguration { InnerDataTypeKey = InnerKey })));

        return (TestConverters.Create(_dataTypeService, _contentTypeFactory, alwaysReturnOptional), outer);
    }

    private object? Convert(string? source, bool innerExists = true, bool alwaysReturnOptional = false)
    {
        var (converter, outer) = Create(innerExists, alwaysReturnOptional);
        object? inter = converter.ConvertSourceToIntermediate(_owner, outer, source, false);
        return converter.ConvertIntermediateToObject(_owner, outer, PropertyCacheLevel.Element, inter, false);
    }

    [Fact]
    public void IsConverter_OnlyForOptionalityProperties()
    {
        var (converter, outer) = Create();
        var other = Substitute.For<IPublishedPropertyType>();
        other.EditorAlias.Returns("Umbraco.TextBox");

        Assert.True(converter.IsConverter(outer));
        Assert.False(converter.IsConverter(other));
    }

    [Theory]
    // Types with an empty value: the wrapped type, made nullable.
    [InlineData(typeof(bool), typeof(bool?))]
    [InlineData(typeof(int), typeof(int?))]
    [InlineData(typeof(decimal), typeof(decimal?))]
    [InlineData(typeof(DayOfWeek), typeof(DayOfWeek?))]
    [InlineData(typeof(string), typeof(string))]
    [InlineData(typeof(IEnumerable<IPublishedContent>), typeof(IEnumerable<IPublishedContent>))]
    [InlineData(typeof(IReadOnlyList<Link>), typeof(IReadOnlyList<Link>))]
    [InlineData(typeof(IList<string>), typeof(IList<string>))]
    [InlineData(typeof(string[]), typeof(string[]))]
    [InlineData(typeof(BlockListModel), typeof(BlockListModel))]
    [InlineData(typeof(BlockGridModel), typeof(BlockGridModel))]
    [InlineData(typeof(IHtmlEncodedString), typeof(IHtmlEncodedString))]
    // Everything else: Optional<T>, as null couldn't tell "set to nothing" from "not set".
    [InlineData(typeof(IPublishedContent), typeof(Optional<IPublishedContent>))]
    [InlineData(typeof(Link), typeof(Optional<Link>))]
    [InlineData(typeof(DateTime), typeof(Optional<DateTime>))]
    [InlineData(typeof(int?), typeof(Optional<int?>))]
    [InlineData(typeof(object), typeof(Optional<object>))]
    [InlineData(typeof(List<string>), typeof(Optional<List<string>>))]
    public void ValueType_FollowsTheReturnTypeRule(Type wrapped, Type expected)
    {
        var (converter, outer) = Create();
        _innerConverter.ValueType = wrapped;

        Assert.Equal(expected, converter.GetPropertyValueType(outer));
        Assert.Equal(PropertyCacheLevel.Elements, converter.GetPropertyCacheLevel(outer));
    }

    [Theory]
    [InlineData(typeof(bool))]
    [InlineData(typeof(string))]
    [InlineData(typeof(IEnumerable<Link>))]
    [InlineData(typeof(Link))]
    public void ValueType_WithAlwaysReturnOptional_IsAlwaysOptional(Type wrapped)
    {
        var (converter, outer) = Create(alwaysReturnOptional: true);
        _innerConverter.ValueType = wrapped;

        Assert.Equal(typeof(Optional<>).MakeGenericType(wrapped), converter.GetPropertyValueType(outer));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"hasValue":false,"value":"draft"}""")]
    public void NotSet_IsNull_IgnoringTheKeptDraftValue(string? source)
    {
        Assert.Null(Convert(source));
        Assert.Null(_innerConverter.LastSource);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NotSet_IsNull_WithAlwaysReturnOptional(bool alwaysReturnOptional)
    {
        Assert.Null(Convert("""{"hasValue":false}""", alwaysReturnOptional: alwaysReturnOptional));
    }

    [Fact]
    public void Set_GoesThroughTheWrappedConverter()
    {
        Assert.Equal("converted:hello", Convert("""{"hasValue":true,"value":"hello"}"""));
    }

    [Fact]
    public void Set_WithAlwaysReturnOptional_IsAnOptional()
    {
        Assert.Equal(new Optional<string>("converted:hello"), Convert("""{"hasValue":true,"value":"hello"}""", alwaysReturnOptional: true));
    }

    [Theory]
    [InlineData("\"text\"", typeof(string))]
    [InlineData("42", typeof(int))]
    [InlineData("1.5", typeof(decimal))]
    [InlineData("true", typeof(bool))]
    public void ScalarInnerValues_ReachTheWrappedConverterAsScalars(string json, Type expectedType)
    {
        Convert($$"""{"hasValue":true,"value":{{json}}}""");

        Assert.IsType(expectedType, _innerConverter.LastSource);
    }

    [Theory]
    [InlineData("""{"markup":"<p>Hi</p>"}""")]
    [InlineData("""["umb://document/abc"]""")]
    public void ObjectAndArrayInnerValues_ReachTheWrappedConverterAsJsonText(string json)
    {
        Convert($$"""{"hasValue":true,"value":{{json}}}""");

        // The same JSON, though not necessarily the same text (e.g. "<" may be escaped).
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(Assert.IsType<string>(_innerConverter.LastSource))));
    }

    public static TheoryData<Type, object> EmptyValues => new()
    {
        { typeof(bool), false },
        { typeof(int), 0 },
        { typeof(string), string.Empty },
        { typeof(IEnumerable<Link>), Array.Empty<Link>() },
        { typeof(IReadOnlyList<string>), Array.Empty<string>() },
        { typeof(string[]), Array.Empty<string>() },
    };

    [Theory]
    [MemberData(nameof(EmptyValues))]
    public void SetToNothing_IsTheEmptyValue(Type wrapped, object empty)
    {
        _innerConverter.ValueType = wrapped;

        foreach (string source in new[] { """{"hasValue":true}""", """{"hasValue":true,"value":null}""" })
        {
            object? value = Convert(source);
            Assert.Equal(empty, value);
            Assert.IsAssignableFrom(wrapped, value);
        }

        Assert.Null(_innerConverter.LastSource);
    }

    [Fact]
    public void SetToNothing_RegisteredEmptyValues()
    {
        _innerConverter.ValueType = typeof(BlockListModel);
        Assert.Same(BlockListModel.Empty, Convert("""{"hasValue":true}"""));

        _innerConverter.ValueType = typeof(BlockGridModel);
        Assert.Same(BlockGridModel.Empty, Convert("""{"hasValue":true}"""));

        _innerConverter.ValueType = typeof(IHtmlEncodedString);
        Assert.Equal(string.Empty, Assert.IsAssignableFrom<IHtmlEncodedString>(Convert("""{"hasValue":true}""")).ToHtmlString());
    }

    [Theory]
    [InlineData(typeof(Link))]
    [InlineData(typeof(IPublishedContent))]
    public void SetToNothing_WithNoEmptyValue_IsAnOptionalHoldingNull(Type wrapped)
    {
        _innerConverter.ValueType = wrapped;

        object? value = Convert("""{"hasValue":true,"value":null}""");

        Assert.IsType(typeof(Optional<>).MakeGenericType(wrapped), value);
        Assert.Null(((dynamic)value!).Value);
    }

    [Fact]
    public void SetToNothing_ForAValueTypeWithNoEmptyValue_IsAnOptionalHoldingItsDefault()
    {
        // A non-nullable value can't hold null. Umbraco's own converters give a value for these anyway
        // (e.g. DateTime.MinValue for a date that isn't filled in).
        _innerConverter.ValueType = typeof(DateTime);

        Assert.Equal(new Optional<DateTime>(default), Convert("""{"hasValue":true,"value":null}"""));
    }

    [Fact]
    public void SetToNothing_WithAlwaysReturnOptional_HoldsTheEmptyValue()
    {
        Assert.Equal(new Optional<string>(string.Empty), Convert("""{"hasValue":true}""", alwaysReturnOptional: true));
    }

    [Fact]
    public void AMissingWrappedDataType_IsNotSet()
    {
        var (converter, outer) = Create(innerExists: false);

        Assert.Equal(typeof(Optional<object>), converter.GetPropertyValueType(outer));
        Assert.Null(Convert("""{"hasValue":true,"value":"hello"}""", innerExists: false));
    }

    [Fact]
    public void AWrappedConverterThatThrows_GivesTheEmptyValue()
    {
        Assert.Equal(string.Empty, Convert("""{"hasValue":true,"value":"throw"}"""));
    }

    [Fact]
    public void AWrappedConverterThatThrows_WithNoEmptyValue_GivesAnOptionalHoldingNull()
    {
        _innerConverter.ValueType = typeof(Link);

        Assert.Equal(new Optional<Link>(null), Convert("""{"hasValue":true,"value":"throw"}"""));
    }

    [Fact]
    public void AWrappedConverterThatThrows_WithAlwaysReturnOptional_GivesAnOptionalHoldingTheEmptyValue()
    {
        Assert.Equal(new Optional<string>(string.Empty), Convert("""{"hasValue":true,"value":"throw"}""", alwaysReturnOptional: true));
    }

    private sealed class LinkEmptyValues : IOptionalityEmptyValueProvider
    {
        public bool HasEmptyValue(Type type) => type == typeof(Link);

        public object GetEmptyValue(Type type) => new Link { Name = "empty" };
    }

    [Fact]
    public void ARegisteredEmptyValue_MakesTheTypeNullableRatherThanOptional()
    {
        _innerConverter.ValueType = typeof(Link);
        IPublishedPropertyType outer = Create().Outer;
        var converter = new OptionalityValueConverter(
            _dataTypeService,
            _contentTypeFactory,
            NullLogger<OptionalityValueConverter>.Instance,
            new OptionalityEmptyValueProviderCollection(() => [new BuiltInEmptyValueProvider(), new LinkEmptyValues()]),
            Options.Create(new OptionalitySettings()));

        Assert.Equal(typeof(Link), converter.GetPropertyValueType(outer));
        object? inter = converter.ConvertSourceToIntermediate(_owner, outer, """{"hasValue":true}""", false);
        Assert.Equal("empty", Assert.IsType<Link>(converter.ConvertIntermediateToObject(_owner, outer, PropertyCacheLevel.Element, inter, false)).Name);
    }

    // Content Delivery API. The fake wrapped converter has no Delivery API conversion of its own, so
    // Umbraco uses its Razor value and type, as it does for such converters.

    private object? ConvertForDeliveryApi(string? source, bool innerExists = true, bool alwaysReturnOptional = false)
    {
        var (converter, outer) = Create(innerExists, alwaysReturnOptional);
        object? inter = converter.ConvertSourceToIntermediate(_owner, outer, source, false);
        return converter.ConvertIntermediateToDeliveryApiObject(_owner, outer, PropertyCacheLevel.Element, inter, false, false);
    }

    [Theory]
    [InlineData(typeof(string), typeof(string))]
    [InlineData(typeof(bool), typeof(bool?))]
    [InlineData(typeof(IEnumerable<Link>), typeof(IEnumerable<Link>))]
    [InlineData(typeof(Link), typeof(OptionalityDeliveryApiValue))]
    [InlineData(typeof(object), typeof(OptionalityDeliveryApiValue))]
    public void DeliveryApiValueType_FollowsTheReturnTypeRule(Type wrapped, Type expected)
    {
        var (converter, outer) = Create();
        _innerConverter.ValueType = wrapped;

        Assert.Equal(expected, converter.GetDeliveryApiPropertyValueType(outer));
    }

    [Fact]
    public void DeliveryApiValueType_WithAlwaysReturnOptional_IsAlwaysTheObject()
    {
        var (converter, outer) = Create(alwaysReturnOptional: true);

        Assert.Equal(typeof(OptionalityDeliveryApiValue), converter.GetDeliveryApiPropertyValueType(outer));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"hasValue":false,"value":"draft"}""")]
    public void DeliveryApi_NotSet_IsNull(string? source)
    {
        Assert.Null(ConvertForDeliveryApi(source));
        Assert.Null(ConvertForDeliveryApi(source, alwaysReturnOptional: true));
        _innerConverter.ValueType = typeof(Link);
        Assert.Null(ConvertForDeliveryApi(source));
    }

    [Fact]
    public void DeliveryApi_Set_IsTheWrappedValue()
    {
        Assert.Equal("converted:hello", ConvertForDeliveryApi("""{"hasValue":true,"value":"hello"}"""));
    }

    [Theory]
    [MemberData(nameof(EmptyValues))]
    public void DeliveryApi_SetToNothing_IsTheEmptyValue(Type wrapped, object empty)
    {
        _innerConverter.ValueType = wrapped;

        Assert.Equal(empty, ConvertForDeliveryApi("""{"hasValue":true}"""));
    }

    [Fact]
    public void DeliveryApi_WithNoEmptyValue_IsTheObject()
    {
        _innerConverter.ValueType = typeof(Link);

        Assert.Equal(new OptionalityDeliveryApiValue(true, null), ConvertForDeliveryApi("""{"hasValue":true}"""));
        Assert.Equal(new OptionalityDeliveryApiValue(true, null), ConvertForDeliveryApi("""{"hasValue":true,"value":"throw"}"""));
    }

    [Fact]
    public void DeliveryApi_WithAlwaysReturnOptional_IsTheObject()
    {
        Assert.Equal(new OptionalityDeliveryApiValue(true, "converted:hello"), ConvertForDeliveryApi("""{"hasValue":true,"value":"hello"}""", alwaysReturnOptional: true));
        Assert.Equal(new OptionalityDeliveryApiValue(true, string.Empty), ConvertForDeliveryApi("""{"hasValue":true}""", alwaysReturnOptional: true));
    }

    [Fact]
    public void DeliveryApi_AWrappedConverterThatThrows_GivesTheEmptyValue()
    {
        Assert.Equal(string.Empty, ConvertForDeliveryApi("""{"hasValue":true,"value":"throw"}"""));
    }

    [Fact]
    public void DeliveryApi_AMissingWrappedDataType_IsNull()
    {
        Assert.Null(ConvertForDeliveryApi("""{"hasValue":true,"value":"hello"}""", innerExists: false));
    }
}
