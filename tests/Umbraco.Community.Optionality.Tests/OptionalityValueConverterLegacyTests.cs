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
    private const string InnerEditorAlias = "Test.Inner";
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

        IPublishedPropertyType inner = Substitute.For<IPublishedPropertyType>();
        inner.EditorAlias.Returns(InnerEditorAlias);
        IPublishedContentTypeFactory contentTypeFactory = Substitute.For<IPublishedContentTypeFactory>();
        contentTypeFactory
            .CreatePropertyType(Arg.Any<IPublishedContentType>(), Arg.Any<string>(), InnerId, Arg.Any<ContentVariation>())
            .Returns(inner);

        _outer = Substitute.For<IPublishedPropertyType>();
        _outer.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        _outer.Alias.Returns("prop");
        _outer.ContentType.Returns(Substitute.For<IPublishedContentType>());
        _outer.DataType.Returns(new PublishedDataType(
            10,
            Constants.PropertyEditors.OptionalityAlias,
            "Umbraco.Community.Optionality.PropertyEditorUi",
            new Lazy<object?>(() => new OptionalityConfiguration { InnerDataTypeKey = InnerKey })));

        // Passes the source through, so the tests see exactly what the wrapped converter was given.
        _innerConverter.IsConverter(inner).Returns(true);
        _innerConverter.ConvertSourceToIntermediate(_owner, inner, Arg.Any<object?>(), Arg.Any<bool>())
            .Returns(call => call.ArgAt<object?>(2));
        _innerConverter.ConvertIntermediateToObject(_owner, inner, Arg.Any<PropertyCacheLevel>(), Arg.Any<object?>(), Arg.Any<bool>())
            .Returns(call => call.ArgAt<object?>(3));

        _converter = new OptionalityValueConverter(
            dataTypeService,
            contentTypeFactory,
            new PropertyValueConverterCollection(() => [_innerConverter]),
            NullLogger<OptionalityValueConverter>.Instance);
    }

    private object? Convert(object? source, Type innerType)
    {
        _innerConverter.GetPropertyValueType(Arg.Any<IPublishedPropertyType>()).Returns(innerType);
        object? inter = _converter.ConvertSourceToIntermediate(_owner, _outer, source, false);
        return _converter.ConvertIntermediateToObject(_owner, _outer, PropertyCacheLevel.Element, inter, false);
    }

    [Fact]
    public void PlainText_IsSet()
    {
        Assert.Equal(new Optional<string>(true, "Some text"), Convert("Some text", typeof(string)));
        _innerConverter.Received().ConvertSourceToIntermediate(_owner, Arg.Any<IPublishedPropertyType>(), "Some text", false);
    }

    [Fact]
    public void AStoredDecimal_ReachesTheWrappedConverterWithoutLosingPrecision()
    {
        const string stored = """{"hasValue":true,"value":12345678901234.5678}""";

        Assert.Equal(new Optional<decimal>(true, 12345678901234.5678m), Convert(stored, typeof(decimal)));
        _innerConverter.Received().ConvertSourceToIntermediate(_owner, Arg.Any<IPublishedPropertyType>(), 12345678901234.5678m, false);
    }

    [Fact]
    public void AnInteger_IsSet()
    {
        // A Numeric property stores an integer, not text.
        Assert.Equal(new Optional<int>(true, 42), Convert(42, typeof(int)));
        _innerConverter.Received().ConvertSourceToIntermediate(_owner, Arg.Any<IPublishedPropertyType>(), 42, false);
    }

    [Fact]
    public void JsonTextSavedBeforeSwitching_ReachesTheWrappedConverterAsItWasStored()
    {
        Assert.Equal(new Optional<string>(true, "[1,2]"), Convert("[1,2]", typeof(string)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NothingOrBlankText_IsNotSet(string? source)
    {
        Assert.Equal(new Optional<string>(false, null), Convert(source, typeof(string)));
        _innerConverter.DidNotReceiveWithAnyArgs().ConvertSourceToIntermediate(default!, default!, default, default);
    }

    [Fact]
    public void NothingSavedForANumeric_IsNotSet()
    {
        Assert.Equal(new Optional<int>(false, 0), Convert(null, typeof(int)));
    }
}
