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
    private const string InnerEditorAlias = "Test.Inner";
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

        // The inner property type mirrors whatever it's created with, like Umbraco's factory.
        _contentTypeFactory
            .CreatePropertyType(Arg.Any<IPublishedContentType>(), Arg.Any<string>(), InnerId, Arg.Any<ContentVariation>())
            .Returns(call =>
            {
                IPublishedPropertyType inner = Substitute.For<IPublishedPropertyType>();
                inner.EditorAlias.Returns(InnerEditorAlias);
                inner.ContentType.Returns(call.ArgAt<IPublishedContentType>(0));
                inner.Alias.Returns(call.ArgAt<string>(1));
                inner.Variations.Returns(call.ArgAt<ContentVariation>(3));
                return inner;
            });

        _innerConverter.IsConverter(Arg.Is<IPublishedPropertyType>(p => p.EditorAlias == InnerEditorAlias)).Returns(true);
        _innerConverter.GetPropertyValueType(Arg.Any<IPublishedPropertyType>()).Returns(typeof(string));
        _innerConverter.ConvertSourceToIntermediate(Arg.Any<IPublishedElement>(), Arg.Any<IPublishedPropertyType>(), Arg.Any<object?>(), Arg.Any<bool>())
            .Returns(call => call.ArgAt<object?>(2));
        _innerConverter.ConvertIntermediateToObject(Arg.Any<IPublishedElement>(), Arg.Any<IPublishedPropertyType>(), Arg.Any<PropertyCacheLevel>(), Arg.Any<object?>(), Arg.Any<bool>())
            .Returns(call => call.ArgAt<object?>(3));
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
        var converter = new OptionalityValueConverter(
            _dataTypeService,
            _contentTypeFactory,
            new PropertyValueConverterCollection(() => [_innerConverter]),
            NullLogger<OptionalityValueConverter>.Instance);
        IPublishedContentType variantPage = Substitute.For<IPublishedContentType>();
        IPublishedContentType otherPage = Substitute.For<IPublishedContentType>();
        IPublishedPropertyType variant = Outer(variantPage, "variantTextstring", ContentVariation.Culture);
        IPublishedPropertyType invariant = Outer(variantPage, "invariantTextstring", ContentVariation.Nothing);
        IPublishedPropertyType elsewhere = Outer(otherPage, "optionalTextstring", ContentVariation.Nothing);
        IPublishedElement owner = Substitute.For<IPublishedElement>();

        foreach (IPublishedPropertyType outer in new[] { variant, invariant, elsewhere })
        {
            object? inter = converter.ConvertSourceToIntermediate(owner, outer, """{"hasValue":true,"value":"x"}""", false);
            Assert.Equal(new Optional<string>(true, "x"), converter.ConvertIntermediateToObject(owner, outer, PropertyCacheLevel.Element, inter, false));
        }

        _innerConverter.Received().ConvertIntermediateToObject(owner, Inner(variantPage, "variantTextstring", ContentVariation.Culture), Arg.Any<PropertyCacheLevel>(), "x", false);
        _innerConverter.Received().ConvertIntermediateToObject(owner, Inner(variantPage, "invariantTextstring", ContentVariation.Nothing), Arg.Any<PropertyCacheLevel>(), "x", false);
        _innerConverter.Received().ConvertIntermediateToObject(owner, Inner(otherPage, "optionalTextstring", ContentVariation.Nothing), Arg.Any<PropertyCacheLevel>(), "x", false);
    }

    [Fact]
    public void ThePropertyType_IsResolvedOnce()
    {
        var converter = new OptionalityValueConverter(
            _dataTypeService,
            _contentTypeFactory,
            new PropertyValueConverterCollection(() => [_innerConverter]),
            NullLogger<OptionalityValueConverter>.Instance);
        IPublishedPropertyType outer = Outer(Substitute.For<IPublishedContentType>(), "prop", ContentVariation.Culture);

        converter.GetPropertyValueType(outer);
        converter.GetPropertyCacheLevel(outer);

        _contentTypeFactory.ReceivedWithAnyArgs(1).CreatePropertyType(default(IPublishedContentType)!, default!, default, default);
    }

    private static IPublishedPropertyType Inner(IPublishedContentType contentType, string alias, ContentVariation variations) =>
        Arg.Is<IPublishedPropertyType>(p => p.ContentType == contentType && p.Alias == alias && p.Variations == variations);
}
