using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>Several properties can share one Optionality Data Type, each with its own variations.</summary>
public class OptionalityValueConverterVariantTests
{
    private const int InnerId = 20;
    private static readonly Guid InnerKey = Guid.NewGuid();

    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();
    private readonly IPublishedContentTypeFactory _contentTypeFactory = Substitute.For<IPublishedContentTypeFactory>();
    private readonly IPropertyValueConverter _innerConverter = Substitute.For<IPropertyValueConverter>();
    private readonly PublishedDataType _sharedDataType = new(
        10,
        Constants.PropertyEditors.OptionalityAlias,
        "Umbraco.Community.Optionality.PropertyEditorUi",
        new Lazy<object?>(() => new OptionalityConfiguration { InnerDataTypeKey = InnerKey }));

    public OptionalityValueConverterVariantTests()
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
        // Like Umbraco's text converters, gives "" for no value.
        _innerConverter.ConvertIntermediateToObject(Arg.Any<IPublishedElement>(), Arg.Any<IPublishedPropertyType>(), Arg.Any<PropertyCacheLevel>(), Arg.Any<object?>(), Arg.Any<bool>())
            .Returns(call => call.ArgAt<object?>(3) ?? string.Empty);
    }

    private IPublishedPropertyType Outer(IPublishedContentType contentType, string alias, ContentVariation variations)
    {
        IPublishedPropertyType outer = Substitute.For<IPublishedPropertyType>();
        outer.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        outer.ContentType.Returns(contentType);
        outer.Alias.Returns(alias);
        outer.Variations.Returns(variations);
        outer.DataType.Returns(_sharedDataType);
        return outer;
    }

    [Fact]
    public void PropertiesSharingADataType_EachGetTheirOwnInnerPropertyType()
    {
        var converter = TestConverters.Create(_dataTypeService, _contentTypeFactory);
        IPublishedContentType variantPage = Substitute.For<IPublishedContentType>();
        IPublishedContentType otherPage = Substitute.For<IPublishedContentType>();
        IPublishedPropertyType variant = Outer(variantPage, "variantTextstring", ContentVariation.Culture);
        IPublishedPropertyType invariant = Outer(variantPage, "invariantTextstring", ContentVariation.Nothing);
        IPublishedPropertyType elsewhere = Outer(otherPage, "optionalTextstring", ContentVariation.Nothing);
        IPublishedElement owner = Substitute.For<IPublishedElement>();

        foreach (IPublishedPropertyType outer in new[] { variant, invariant, elsewhere })
        {
            object? inter = converter.ConvertSourceToIntermediate(owner, outer, """{"hasValue":true,"value":"x"}""", false);
            Assert.Equal("x", converter.ConvertIntermediateToObject(owner, outer, PropertyCacheLevel.Element, inter, false));
        }

        _innerConverter.Received().ConvertIntermediateToObject(owner, Inner(variantPage, "variantTextstring", ContentVariation.Culture), Arg.Any<PropertyCacheLevel>(), "x", false);
        _innerConverter.Received().ConvertIntermediateToObject(owner, Inner(variantPage, "invariantTextstring", ContentVariation.Nothing), Arg.Any<PropertyCacheLevel>(), "x", false);
        _innerConverter.Received().ConvertIntermediateToObject(owner, Inner(otherPage, "optionalTextstring", ContentVariation.Nothing), Arg.Any<PropertyCacheLevel>(), "x", false);
    }

    [Theory]
    [InlineData(ContentVariation.Segment)]
    [InlineData(ContentVariation.CultureAndSegment)]
    public void APropertyVaryingBySegment_GetsAnInnerPropertyTypeVaryingTheSameWay(ContentVariation variations)
    {
        var converter = TestConverters.Create(_dataTypeService, _contentTypeFactory);
        IPublishedContentType page = Substitute.For<IPublishedContentType>();
        IPublishedPropertyType outer = Outer(page, "segmentTextstring", variations);
        IPublishedElement owner = Substitute.For<IPublishedElement>();

        object? inter = converter.ConvertSourceToIntermediate(owner, outer, """{"hasValue":true,"value":"For members"}""", false);

        Assert.Equal("For members", converter.ConvertIntermediateToObject(owner, outer, PropertyCacheLevel.Element, inter, false));
        _innerConverter.Received().ConvertIntermediateToObject(owner, Inner(page, "segmentTextstring", variations), Arg.Any<PropertyCacheLevel>(), "For members", false);
    }

    [Fact]
    public void ThePropertyType_IsResolvedOnce()
    {
        var converter = TestConverters.Create(_dataTypeService, _contentTypeFactory);
        IPublishedPropertyType outer = Outer(Substitute.For<IPublishedContentType>(), "prop", ContentVariation.Culture);

        converter.GetPropertyValueType(outer);
        converter.GetPropertyCacheLevel(outer);

        _contentTypeFactory.ReceivedWithAnyArgs(1).CreatePropertyType(default(IPublishedContentType)!, default!, default, default);
    }

    private static IPublishedPropertyType Inner(IPublishedContentType contentType, string alias, ContentVariation variations) =>
        Arg.Is<IPublishedPropertyType>(p => p.ContentType == contentType && p.Alias == alias && p.Variations == variations);
}
