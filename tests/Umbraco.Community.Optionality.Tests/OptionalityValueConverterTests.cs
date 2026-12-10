using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

public class OptionalityValueConverterTests
{
    private const string InnerEditorAlias = "Test.Inner";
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
            Equals(inter, "throw") ? throw new InvalidOperationException("Can't read this") : ValueType == typeof(string) ? $"converted:{inter}" : inter;
    }

    private (OptionalityValueConverter Converter, IPublishedPropertyType Outer) Create(bool innerExists = true)
    {
        var innerType = Substitute.For<IPublishedPropertyType>();
        innerType.EditorAlias.Returns(InnerEditorAlias);

        IDataType? innerDataType = null;
        if (innerExists)
        {
            innerDataType = Substitute.For<IDataType>();
            innerDataType.Id.Returns(InnerId);
            innerDataType.Key.Returns(InnerKey);
        }

        _dataTypeService.GetAsync(InnerKey).Returns(innerDataType);

        var contentType = Substitute.For<IPublishedContentType>();
        _contentTypeFactory.CreatePropertyType(contentType, "prop", InnerId, ContentVariation.Nothing).Returns(innerType);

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

        var converters = new PropertyValueConverterCollection(() => [_innerConverter]);
        return (new OptionalityValueConverter(_dataTypeService, _contentTypeFactory, converters, NullLogger<OptionalityValueConverter>.Instance), outer);
    }

    private object? Convert(string? source, bool innerExists = true)
    {
        var (converter, outer) = Create(innerExists);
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

    [Fact]
    public void ValueType_IsOptionalOfTheWrappedType()
    {
        var (converter, outer) = Create();
        _innerConverter.ValueType = typeof(int);

        Assert.Equal(typeof(Optional<int>), converter.GetPropertyValueType(outer));
        Assert.Equal(PropertyCacheLevel.Elements, converter.GetPropertyCacheLevel(outer));
    }

    [Fact]
    public void NoStoredValue_IsNotSet()
    {
        var value = Assert.IsType<Optional<string>>(Convert(null));
        Assert.False(value.HasValue);
    }

    [Fact]
    public void NotSet_IgnoresTheKeptDraftValue()
    {
        var value = Assert.IsType<Optional<string>>(Convert("""{"hasValue":false,"value":"draft"}"""));

        Assert.False(value.HasValue);
        Assert.Null(value.Value);
        Assert.Null(_innerConverter.LastSource);
    }

    [Fact]
    public void Set_GoesThroughTheWrappedConverter()
    {
        var value = Assert.IsType<Optional<string>>(Convert("""{"hasValue":true,"value":"hello"}"""));

        Assert.True(value.HasValue);
        Assert.Equal("converted:hello", value.Value);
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
    [InlineData("""{"hasValue":true}""")]
    [InlineData("""{"hasValue":true,"value":null}""")]
    public void SetWithNoInnerValue_ReachesTheWrappedConverterAsNull(string source)
    {
        var value = Assert.IsType<Optional<string>>(Convert(source));

        Assert.True(value.HasValue);
        Assert.Equal(1, _innerConverter.SourceCalls);
        Assert.Null(_innerConverter.LastSource);
    }

    [Theory]
    [InlineData("""{"markup":"<p>Hi</p>"}""")]
    [InlineData("""["umb://document/abc"]""")]
    public void ObjectAndArrayInnerValues_ReachTheWrappedConverterAsJsonText(string json)
    {
        Convert($$"""{"hasValue":true,"value":{{json}}}""");

        // The same JSON, though not necessarily the same text (e.g. "<" may be escaped).
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(json), System.Text.Json.Nodes.JsonNode.Parse(Assert.IsType<string>(_innerConverter.LastSource))));
    }

    [Fact]
    public void AMissingWrappedDataType_IsNotSet()
    {
        Assert.False(((dynamic)Convert("""{"hasValue":true,"value":"hello"}""", innerExists: false)!).HasValue);
    }

    [Fact]
    public void AWrappedConverterThatThrows_GivesSetWithTheDefaultValue()
    {
        var value = Assert.IsType<Optional<string>>(Convert("""{"hasValue":true,"value":"throw"}"""));

        Assert.True(value.HasValue);
        Assert.Null(value.Value);
    }
}
