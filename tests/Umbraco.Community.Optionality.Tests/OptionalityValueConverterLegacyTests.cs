using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>Values saved before a property was switched to Optionality, read on the front end.</summary>
public class OptionalityValueConverterLegacyTests
{
    private const int InnerId = 20;
    private static readonly Guid InnerKey = Guid.NewGuid();

    private readonly IPublishedElement _owner = Substitute.For<IPublishedElement>();
    private readonly IPropertyValueConverter _innerConverter = Substitute.For<IPropertyValueConverter>();
    private readonly OptionalityValueConverter _converter;
    private readonly IPublishedPropertyType _outer;

    public OptionalityValueConverterLegacyTests()
    {
        IDataTypeService dataTypeService = Substitute.For<IDataTypeService>();
        IDataType innerDataType = Substitute.For<IDataType>();
        innerDataType.Id.Returns(InnerId);
        innerDataType.Key.Returns(InnerKey);
        dataTypeService.GetAsync(InnerKey).Returns(innerDataType);

        IPublishedContentTypeFactory contentTypeFactory = Substitute.For<IPublishedContentTypeFactory>();
        InnerPropertyTypes.Setup(contentTypeFactory, InnerId, _innerConverter);

        _outer = Substitute.For<IPublishedPropertyType>();
        _outer.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        _outer.Alias.Returns("prop");
        _outer.ContentType.Returns(Substitute.For<IPublishedContentType>());
        _outer.DataType.Returns(new PublishedDataType(
            10,
            Constants.PropertyEditors.OptionalityAlias,
            "Umbraco.Community.Optionality.PropertyEditorUi",
            new Lazy<object?>(() => new OptionalityConfiguration { InnerDataTypeKey = InnerKey })));

        // Passes the source through, so the tests see exactly what the wrapped converter was given. For
        // no value, gives what Umbraco's text and number converters give: "" or 0.
        _innerConverter.IsConverter(Arg.Any<IPublishedPropertyType>()).Returns(true);
        _innerConverter.ConvertSourceToIntermediate(Arg.Any<IPublishedElement>(), Arg.Any<IPublishedPropertyType>(), Arg.Any<object?>(), Arg.Any<bool>())
            .Returns(call => call.ArgAt<object?>(2));
        _innerConverter.ConvertIntermediateToObject(Arg.Any<IPublishedElement>(), Arg.Any<IPublishedPropertyType>(), Arg.Any<PropertyCacheLevel>(), Arg.Any<object?>(), Arg.Any<bool>())
            .Returns(call => call.ArgAt<object?>(3) ?? (_innerType == typeof(string) ? string.Empty : Activator.CreateInstance(_innerType)));

        _converter = TestConverters.Create(dataTypeService, contentTypeFactory);
    }

    private Type _innerType = typeof(string);

    private object? Convert(object? source, Type innerType)
    {
        _innerType = innerType;
        _innerConverter.GetPropertyValueType(Arg.Any<IPublishedPropertyType>()).Returns(innerType);
        object? inter = _converter.ConvertSourceToIntermediate(_owner, _outer, source, false);
        return _converter.ConvertIntermediateToObject(_owner, _outer, PropertyCacheLevel.Element, inter, false);
    }

    [Fact]
    public void PlainText_IsSet()
    {
        Assert.Equal("Some text", Convert("Some text", typeof(string)));
        _innerConverter.Received().ConvertSourceToIntermediate(_owner, Arg.Any<IPublishedPropertyType>(), "Some text", false);
    }

    [Fact]
    public void AStoredDecimal_ReachesTheWrappedConverterWithoutLosingPrecision()
    {
        const string stored = """{"hasValue":true,"value":12345678901234.5678}""";

        Assert.Equal(12345678901234.5678m, Convert(stored, typeof(decimal)));
        _innerConverter.Received().ConvertSourceToIntermediate(_owner, Arg.Any<IPublishedPropertyType>(), 12345678901234.5678m, false);
    }

    [Fact]
    public void AnInteger_IsSet()
    {
        // A Numeric property stores an integer, not text.
        Assert.Equal(42, Convert(42, typeof(int)));
        _innerConverter.Received().ConvertSourceToIntermediate(_owner, Arg.Any<IPublishedPropertyType>(), 42, false);
    }

    [Fact]
    public void JsonTextSavedBeforeSwitching_ReachesTheWrappedConverterAsItWasStored()
    {
        Assert.Equal("[1,2]", Convert("[1,2]", typeof(string)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NothingOrBlankText_IsNotSet(string? source)
    {
        Assert.Null(Convert(source, typeof(string)));
        _innerConverter.DidNotReceiveWithAnyArgs().ConvertSourceToIntermediate(default!, default!, default, default);
    }

    [Fact]
    public void NothingSavedForANumeric_IsNotSet()
    {
        Assert.Null(Convert(null, typeof(int)));
    }
}
