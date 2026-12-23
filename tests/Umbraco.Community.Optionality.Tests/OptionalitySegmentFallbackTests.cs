using System.Reflection;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.Optionality.PropertyEditors;
using Umbraco.Extensions;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>
/// What the README says about segments: Umbraco falls back to the default segment's value when a
/// segment has none, so "Has value" off in a segment gives the default segment's value, and on with
/// an empty value blanks it. Read through Umbraco's own <see cref="PublishedValueFallback"/>, as
/// Models Builder's properties are.
/// </summary>
public class OptionalitySegmentFallbackTests
{
    private const int InnerId = 20;
    private const string Alias = "strapline";
    private static readonly Guid InnerKey = Guid.NewGuid();

    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();
    private readonly IPublishedContentTypeFactory _contentTypeFactory = Substitute.For<IPublishedContentTypeFactory>();
    private readonly IPropertyValueConverter _innerConverter = Substitute.For<IPropertyValueConverter>();
    private readonly IVariationContextAccessor _variationContextAccessor = Substitute.For<IVariationContextAccessor>();
    private readonly IPublishedPropertyType _outer = Substitute.For<IPublishedPropertyType>();
    private readonly OptionalityValueConverter _converter;

    public OptionalitySegmentFallbackTests()
    {
        IDataType innerDataType = Substitute.For<IDataType>();
        innerDataType.Id.Returns(InnerId);
        innerDataType.Key.Returns(InnerKey);
        _dataTypeService.GetAsync(InnerKey).Returns(innerDataType);

        InnerPropertyTypes.Setup(_contentTypeFactory, InnerId, _innerConverter);
        _innerConverter.IsConverter(Arg.Is<IPublishedPropertyType>(p => p.EditorAlias == InnerPropertyTypes.InnerEditorAlias)).Returns(true);
        _innerConverter.GetPropertyValueType(Arg.Any<IPublishedPropertyType>()).Returns(typeof(string));
        _innerConverter.ConvertSourceToIntermediate(Arg.Any<IPublishedElement>(), Arg.Any<IPublishedPropertyType>(), Arg.Any<object?>(), Arg.Any<bool>())
            .Returns(call => call.ArgAt<object?>(2));
        // Like Umbraco's Textstring converter, which gives "" for no value.
        _innerConverter.ConvertIntermediateToObject(Arg.Any<IPublishedElement>(), Arg.Any<IPublishedPropertyType>(), Arg.Any<PropertyCacheLevel>(), Arg.Any<object?>(), Arg.Any<bool>())
            .Returns(call => call.ArgAt<object?>(3) ?? string.Empty);

        _outer.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        _outer.Alias.Returns(Alias);
        _outer.ContentType.Returns(Substitute.For<IPublishedContentType>());
        _outer.Variations.Returns(ContentVariation.Segment);
        _outer.DataType.Returns(new PublishedDataType(
            10,
            Constants.PropertyEditors.OptionalityAlias,
            "Umbraco.Community.Optionality.PropertyEditorUi",
            new Lazy<object?>(() => new OptionalityConfiguration { InnerDataTypeKey = InnerKey })));

        _converter = TestConverters.Create(_dataTypeService, _contentTypeFactory);
    }

    private static string Envelope(bool hasValue, string value) =>
        $$"""{"hasValue":{{(hasValue ? "true" : "false")}},"value":"{{value}}","dataType":"{{InnerKey}}"}""";

    /// <summary>
    /// A page with the property's stored values by segment ("" is the default segment), read as a
    /// template reads it: through the generated property, in the request's segment.
    /// </summary>
    private string? ReadInSegment(string segment, Dictionary<string, string> stored)
    {
        _variationContextAccessor.VariationContext.Returns(new VariationContext(null, segment));

        IPublishedElement page = Substitute.For<IPublishedElement>();
        IPublishedContentType contentType = Substitute.For<IPublishedContentType>();
        contentType.GetPropertyType(Alias).Returns(_outer);
        page.ContentType.Returns(contentType);
        page.GetProperty(Alias).Returns(new SegmentedProperty(_outer, _converter, page, _variationContextAccessor, stored));

        // As Models Builder's generated properties read it: this.Value<string>(_publishedValueFallback, alias).
        return page.Value<string>(CreateFallback(_variationContextAccessor), Alias);
    }

    [Fact]
    public void Set_InTheSegment_GivesTheSegmentsValue() =>
        Assert.Equal("For members", ReadInSegment("members", new() { [""] = Envelope(true, "Default"), ["members"] = Envelope(true, "For members") }));

    [Fact]
    public void NotSet_InTheSegment_FallsBackToTheDefaultSegment() =>
        Assert.Equal("Default", ReadInSegment("members", new() { [""] = Envelope(true, "Default"), ["members"] = Envelope(false, "Kept") }));

    [Fact]
    public void NothingSaved_ForTheSegment_FallsBackToTheDefaultSegment() =>
        Assert.Equal("Default", ReadInSegment("members", new() { [""] = Envelope(true, "Default") }));

    [Fact]
    public void SetToNothing_InTheSegment_DoesntFallBack() =>
        Assert.Equal(string.Empty, ReadInSegment("members", new() { [""] = Envelope(true, "Default"), ["members"] = Envelope(true, string.Empty) }));

    [Fact]
    public void NotSet_InTheSegmentOrTheDefaultSegment_IsNull() =>
        Assert.Null(ReadInSegment("members", new() { [""] = Envelope(false, "Kept"), ["members"] = Envelope(false, "Kept") }));

    [Fact]
    public void SetToNothing_InTheDefaultSegment_IsWhatASegmentWithoutAValueGets() =>
        Assert.Equal(string.Empty, ReadInSegment("members", new() { [""] = Envelope(true, string.Empty), ["members"] = Envelope(false, "Kept") }));

    /// <summary>What Umbraco's published property asks the converter at each level, which decides whether it falls back.</summary>
    [Theory]
    [InlineData(true, "", null, null, true)]
    [InlineData(true, "x", null, null, true)]
    [InlineData(false, "", null, false, null)]
    [InlineData(false, "x", null, false, null)]
    public void IsValue_AtEachLevel(bool hasValue, string value, bool? atSource, bool? atInter, bool? atObject)
    {
        IPublishedElement owner = Substitute.For<IPublishedElement>();
        string source = Envelope(hasValue, value);
        object? inter = _converter.ConvertSourceToIntermediate(owner, _outer, source, false);

        Assert.Equal(atSource, _converter.IsValue(source, PropertyValueLevel.Source));
        Assert.Equal(atInter, _converter.IsValue(inter, PropertyValueLevel.Inter));
        if (atObject is not null)
        {
            object? converted = _converter.ConvertIntermediateToObject(owner, _outer, PropertyCacheLevel.Element, inter, false);
            Assert.Equal(value, converted);
            Assert.Equal(atObject, _converter.IsValue(converted, PropertyValueLevel.Object));
        }
    }

    /// <summary>
    /// Umbraco's own fallback. Its constructor differs between Umbraco versions (Umbraco 18 adds a
    /// rendering context accessor, which 19 requires), so it's made from whichever one there is.
    /// </summary>
    private static IPublishedValueFallback CreateFallback(IVariationContextAccessor variationContextAccessor)
    {
        ConstructorInfo constructor = typeof(PublishedValueFallback).GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        object?[] arguments = constructor.GetParameters()
            .Select(p => p.ParameterType == typeof(IVariationContextAccessor) ? variationContextAccessor
                : p.ParameterType == typeof(ServiceContext) ? ServiceContext.CreatePartial()
                : Substitute.For([p.ParameterType], []))
            .ToArray();
        return (IPublishedValueFallback)constructor.Invoke(arguments);
    }

    /// <summary>
    /// A published property holding a value per segment, which reads them as Umbraco's published
    /// properties do: the request's segment when none is given, and <c>HasValue</c> asking the
    /// converter at each level until one answers.
    /// </summary>
    private sealed class SegmentedProperty(
        IPublishedPropertyType propertyType,
        IPropertyValueConverter converter,
        IPublishedElement owner,
        IVariationContextAccessor variationContextAccessor,
        Dictionary<string, string> stored) : IPublishedProperty
    {
        public IPublishedPropertyType PropertyType => propertyType;

        public string Alias => propertyType.Alias;

        public bool HasValue(string? culture = null, string? segment = null)
        {
            object? source = Source(culture, segment);
            if (converter.IsValue(source, PropertyValueLevel.Source) is bool fromSource)
            {
                return fromSource;
            }

            object? inter = converter.ConvertSourceToIntermediate(owner, propertyType, source, false);
            if (converter.IsValue(inter, PropertyValueLevel.Inter) is bool fromInter)
            {
                return fromInter;
            }

            object? value = converter.ConvertIntermediateToObject(owner, propertyType, PropertyCacheLevel.Element, inter, false);
            return converter.IsValue(value, PropertyValueLevel.Object) ?? false;
        }

        public object? GetSourceValue(string? culture = null, string? segment = null) => Source(culture, segment);

        public object? GetValue(string? culture = null, string? segment = null)
        {
            object? inter = converter.ConvertSourceToIntermediate(owner, propertyType, Source(culture, segment), false);
            return converter.ConvertIntermediateToObject(owner, propertyType, PropertyCacheLevel.Element, inter, false);
        }

        public object? GetDeliveryApiValue(bool expanding, string? culture = null, string? segment = null) => throw new NotSupportedException();

        private string? Source(string? culture, string? segment)
        {
            variationContextAccessor.ContextualizeVariation(propertyType.Variations, Alias, ref culture, ref segment);
            return stored.GetValueOrDefault(segment ?? string.Empty);
        }
    }
}
