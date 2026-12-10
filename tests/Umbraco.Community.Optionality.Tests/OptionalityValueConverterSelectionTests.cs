using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>
/// The wrapped Data Type's converter is the one Umbraco would use without Optionality (#17): a
/// specific converter wins over a <see cref="DefaultPropertyValueConverterAttribute"/> one, whatever
/// their order. Before, the first converter that matched won, so True/false came out as an int.
/// </summary>
public class OptionalityValueConverterSelectionTests
{
    private const int InnerId = 20;
    private static readonly Guid InnerKey = Guid.NewGuid();

    [DefaultPropertyValueConverter]
    private sealed class GenericConverter : PropertyValueConverterBase
    {
        public override bool IsConverter(IPublishedPropertyType propertyType) => true;

        public override Type GetPropertyValueType(IPublishedPropertyType propertyType) => typeof(int);

        public override object? ConvertIntermediateToObject(IPublishedElement owner, IPublishedPropertyType propertyType, PropertyCacheLevel referenceCacheLevel, object? inter, bool preview) => 0;
    }

    private sealed class SpecificConverter : PropertyValueConverterBase
    {
        public override bool IsConverter(IPublishedPropertyType propertyType) =>
            propertyType.EditorAlias == InnerPropertyTypes.InnerEditorAlias;

        public override Type GetPropertyValueType(IPublishedPropertyType propertyType) => typeof(bool);

        public override PropertyCacheLevel GetPropertyCacheLevel(IPublishedPropertyType propertyType) => PropertyCacheLevel.None;

        public override object? ConvertIntermediateToObject(IPublishedElement owner, IPublishedPropertyType propertyType, PropertyCacheLevel referenceCacheLevel, object? inter, bool preview) =>
            Equals(inter, 1L) || Equals(inter, 1) || Equals(inter, true);
    }

    private static (OptionalityValueConverter Converter, IPublishedPropertyType Outer) Create(params IPropertyValueConverter[] converters)
    {
        IDataTypeService dataTypeService = Substitute.For<IDataTypeService>();
        IDataType innerDataType = Substitute.For<IDataType>();
        innerDataType.Id.Returns(InnerId);
        innerDataType.Key.Returns(InnerKey);
        dataTypeService.GetAsync(InnerKey).Returns(innerDataType);

        IPublishedContentTypeFactory contentTypeFactory = Substitute.For<IPublishedContentTypeFactory>();
        InnerPropertyTypes.Setup(contentTypeFactory, InnerId, converters);

        IPublishedPropertyType outer = Substitute.For<IPublishedPropertyType>();
        outer.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        outer.Alias.Returns("prop");
        outer.ContentType.Returns(Substitute.For<IPublishedContentType>());
        outer.DataType.Returns(new PublishedDataType(
            10,
            Constants.PropertyEditors.OptionalityAlias,
            "Umbraco.Community.Optionality.PropertyEditorUi",
            new Lazy<object?>(() => new OptionalityConfiguration { InnerDataTypeKey = InnerKey })));

        return (new OptionalityValueConverter(dataTypeService, contentTypeFactory, NullLogger<OptionalityValueConverter>.Instance), outer);
    }

    [Fact]
    public void ASpecificConverter_WinsOverADefaultOne_EvenWhenListedSecond()
    {
        var (converter, outer) = Create(new GenericConverter(), new SpecificConverter());

        Assert.Equal(typeof(Optional<bool>), converter.GetPropertyValueType(outer));
        Assert.Equal(PropertyCacheLevel.None, converter.GetPropertyCacheLevel(outer));

        IPublishedElement owner = Substitute.For<IPublishedElement>();
        object? inter = converter.ConvertSourceToIntermediate(owner, outer, """{"hasValue":true,"value":1}""", false);
        Assert.Equal(new Optional<bool>(true, true), converter.ConvertIntermediateToObject(owner, outer, PropertyCacheLevel.Element, inter, false));
    }

    [Fact]
    public void WithNoMatchingConverter_TheValueIsAnObject()
    {
        var (converter, outer) = Create();

        Assert.Equal(typeof(Optional<object>), converter.GetPropertyValueType(outer));

        IPublishedElement owner = Substitute.For<IPublishedElement>();
        object? inter = converter.ConvertSourceToIntermediate(owner, outer, """{"hasValue":true,"value":"text"}""", false);
        Assert.Equal(new Optional<object>(true, "text"), converter.ConvertIntermediateToObject(owner, outer, PropertyCacheLevel.Element, inter, false));
    }
}
