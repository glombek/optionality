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
    private readonly Dictionary<string, Type> _modelTypes = [];

    /// <summary>Stands in for the wrapped Data Type's converter: records the source it's given, and
    /// returns it prefixed (or throws, for "throw"). For no value, it gives what Umbraco's converters
    /// give for its type, unless <see cref="NoValue"/> says otherwise.</summary>
    private sealed class FakeInnerConverter : IPropertyValueConverter
    {
        public Type ValueType { get; set; } = typeof(string);

        public Func<object?>? NoValue { get; set; }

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
                null => NoValue is null ? EmptyFor(ValueType) : NoValue(),
                "throw" => throw new InvalidOperationException("Can't read this"),
                _ when ValueType == typeof(string) => $"converted:{inter}",
                _ => inter,
            };

        private static object? EmptyFor(Type type) => type switch
        {
            _ when type == typeof(string) => string.Empty,
            { IsValueType: true } when Nullable.GetUnderlyingType(type) is null => Activator.CreateInstance(type),
            { IsArray: true } => Array.CreateInstance(type.GetElementType()!, 0),
            { IsInterface: true, IsGenericType: true } when type.GetGenericArguments() is [Type item] => Array.CreateInstance(item, 0),
            _ when type == typeof(BlockListModel) => BlockListModel.Empty,
            _ when type == typeof(BlockGridModel) => BlockGridModel.Empty,
            _ when type == typeof(IHtmlEncodedString) => new HtmlEncodedString(string.Empty),
            _ => null,
        };
    }

    private (OptionalityValueConverter Converter, IPublishedPropertyType Outer) Create(bool innerExists = true, bool alwaysReturnOptional = false, params IOptionalityEmptyValueProvider[] providers)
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
        InnerPropertyTypes.Setup(_contentTypeFactory, InnerId, _modelTypes, _innerConverter);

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

        return (TestConverters.Create(_dataTypeService, _contentTypeFactory, alwaysReturnOptional, providers), outer);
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
    [InlineData(typeof(List<string>), typeof(List<string>))]
    [InlineData(typeof(BlockListModel), typeof(BlockListModel))]
    [InlineData(typeof(BlockGridModel), typeof(BlockGridModel))]
    [InlineData(typeof(IHtmlEncodedString), typeof(IHtmlEncodedString))]
    // Everything else: Optional<T>, as null couldn't tell "set to nothing" from "not set".
    [InlineData(typeof(IPublishedContent), typeof(Optional<IPublishedContent>))]
    [InlineData(typeof(Link), typeof(Optional<Link>))]
    [InlineData(typeof(DateTime), typeof(Optional<DateTime>))]
    [InlineData(typeof(int?), typeof(Optional<int?>))]
    [InlineData(typeof(object), typeof(Optional<object>))]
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
    [InlineData(RichTextWithBlocks)]
    [InlineData("""["umb://document/abc"]""")]
    public void ObjectAndArrayInnerValues_ReachTheWrappedConverterAsJsonText(string json)
    {
        Convert($$"""{"hasValue":true,"value":{{json}}}""");

        // The same JSON, though not necessarily the same text (e.g. "<" may be escaped).
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(Assert.IsType<string>(_innerConverter.LastSource))));
    }

    /// <summary>Rich Text with a block in it, as the Rich Text editor stores it.</summary>
    private const string RichTextWithBlocks = """
        {"markup":"<p>Hi</p><umb-rte-block data-content-key=\"8a7c5bd4-0d8f-4b5e-9f3d-6c0e1d1a2b3c\"><!--Umbraco-Block--></umb-rte-block>",
         "blocks":{"layout":{"Umbraco.RichText":[{"contentKey":"8a7c5bd4-0d8f-4b5e-9f3d-6c0e1d1a2b3c"}]},
                   "contentData":[{"key":"8a7c5bd4-0d8f-4b5e-9f3d-6c0e1d1a2b3c","contentTypeKey":"3c2d1e0f-1a2b-4c3d-8e4f-5a6b7c8d9e0f","values":[{"alias":"heading","value":"A callout"}]}],
                   "settingsData":[],"expose":[{"contentKey":"8a7c5bd4-0d8f-4b5e-9f3d-6c0e1d1a2b3c","culture":null,"segment":null}]}}
        """;

    [Fact]
    public void RichTextSavedInTheBackoffice_ReachesTheWrappedConverterAsItsOwnJsonText()
    {
        // Rich Text's value type is text, so the backoffice saves its JSON as a string in the envelope. It's
        // handed on as that same text. OptionalityValueConverterRichTextTests renders it with Umbraco's converter.
        string stored = new JsonObject { ["hasValue"] = true, ["value"] = RichTextWithBlocks }.ToJsonString();

        Convert(stored);

        Assert.Equal(RichTextWithBlocks, Assert.IsType<string>(_innerConverter.LastSource));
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
        public bool? HasEmptyValue(IPublishedPropertyType wrapped, Type type) => type == typeof(Link) ? true : null;

        public object GetEmptyValue(IPublishedPropertyType wrapped, Type type) => new Link { Name = "empty" };
    }

    [Fact]
    public void ARegisteredEmptyValue_MakesTheTypeNullableRatherThanOptional()
    {
        _innerConverter.ValueType = typeof(Link);
        var (converter, outer) = Create(providers: new LinkEmptyValues());

        Assert.Equal(typeof(Link), converter.GetPropertyValueType(outer));
        object? inter = converter.ConvertSourceToIntermediate(_owner, outer, """{"hasValue":true}""", false);
        Assert.Equal("empty", Assert.IsType<Link>(converter.ConvertIntermediateToObject(_owner, outer, PropertyCacheLevel.Element, inter, false)).Name);
    }

    // A third-party type: its empty value is whatever its converter gives for no value.
    private sealed record Rating(int Stars)
    {
        public static readonly Rating None = new(0);
    }

    [Fact]
    public void ATypeWhoseConverterGivesAValueForNoValue_IsNullable_WithThatAsItsEmptyValue()
    {
        _innerConverter.ValueType = typeof(Rating);
        _innerConverter.NoValue = () => Rating.None;
        var (converter, outer) = Create();

        Assert.Equal(typeof(Rating), converter.GetPropertyValueType(outer));
        Assert.Same(Rating.None, Convert("""{"hasValue":true}"""));
        Assert.Null(Convert("""{"hasValue":false}"""));
    }

    [Fact]
    public void ATypeWhoseConverterGivesNullForNoValue_IsOptional()
    {
        _innerConverter.ValueType = typeof(Rating);
        var (converter, outer) = Create();

        Assert.Equal(typeof(Optional<Rating>), converter.GetPropertyValueType(outer));
        Assert.Equal(new Optional<Rating>(null), Convert("""{"hasValue":true}"""));
    }

    [Fact]
    public void AValueTypeWhoseConverterGivesNullForNoValue_IsNullable_WithItsDefault()
    {
        // As Umbraco reads it for a plain property.
        _innerConverter.ValueType = typeof(int);
        _innerConverter.NoValue = () => null;
        var (converter, outer) = Create();

        Assert.Equal(typeof(int?), converter.GetPropertyValueType(outer));
        Assert.Equal(0, Convert("""{"hasValue":true}"""));
        Assert.Equal(0, ConvertForDeliveryApi("""{"hasValue":true}"""));
    }

    [Fact]
    public void ANullableTypeWhoseConverterGivesAValueForNoValue_IsUnchanged()
    {
        _innerConverter.ValueType = typeof(int?);
        _innerConverter.NoValue = () => 0;
        var (converter, outer) = Create();

        Assert.Equal(typeof(int?), converter.GetPropertyValueType(outer));
        Assert.Equal(typeof(int?), converter.GetDeliveryApiPropertyValueType(outer));
        foreach (Func<string?, object?> convert in new Func<string?, object?>[] { s => Convert(s), s => ConvertForDeliveryApi(s) })
        {
            Assert.Null(convert("""{"hasValue":false}"""));
            Assert.Equal(0, convert("""{"hasValue":true}"""));
            Assert.Equal(5, convert("""{"hasValue":true,"value":5}"""));
        }
    }

    [Fact]
    public void ANullableTypeWithARegisteredEmptyValue_IsUnchanged()
    {
        _innerConverter.ValueType = typeof(int?);
        var (converter, outer) = Create(providers: new NullableIntEmptyValues());

        Assert.Equal(typeof(int?), converter.GetPropertyValueType(outer));
        Assert.Equal(typeof(int?), converter.GetDeliveryApiPropertyValueType(outer));
        object? inter = converter.ConvertSourceToIntermediate(_owner, outer, """{"hasValue":true}""", false);
        Assert.Equal(-1, converter.ConvertIntermediateToObject(_owner, outer, PropertyCacheLevel.Element, inter, false));
        Assert.Equal(-1, converter.ConvertIntermediateToDeliveryApiObject(_owner, outer, PropertyCacheLevel.Element, inter, false, false));
    }

    private sealed class NullableIntEmptyValues : IOptionalityEmptyValueProvider
    {
        public bool? HasEmptyValue(IPublishedPropertyType wrapped, Type type) => type == typeof(int?) ? true : null;

        public object GetEmptyValue(IPublishedPropertyType wrapped, Type type) => -1;
    }

    public static TheoryData<Type, Type> ListsAConverterLeavesNull => new()
    {
        { typeof(List<Rating>), typeof(List<Rating>) },
        { typeof(IEnumerable<Rating>), typeof(Rating[]) },
        { typeof(IReadOnlyList<Rating>), typeof(Rating[]) },
        { typeof(Rating[]), typeof(Rating[]) },
    };

    [Theory]
    [MemberData(nameof(ListsAConverterLeavesNull))]
    public void AListWhoseConverterGivesNullForNoValue_IsNullable_AndEmptyWhenSetToNothing(Type wrapped, Type empty)
    {
        _innerConverter.ValueType = wrapped;
        _innerConverter.NoValue = () => null;
        var (converter, outer) = Create();

        Assert.Equal(wrapped, converter.GetPropertyValueType(outer));
        object? value = Convert("""{"hasValue":true}""");
        Assert.IsType(empty, value);
        Assert.Empty((System.Collections.IEnumerable)value!);
        Assert.Empty((System.Collections.IEnumerable)ConvertForDeliveryApi("""{"hasValue":true}""")!);
    }

    public static TheoryData<Type, Type> ListsOfModels => new()
    {
        { typeof(IEnumerable<>).MakeGenericType(ModelType.For("newThing")), typeof(Rating[]) },
        { typeof(IReadOnlyList<>).MakeGenericType(ModelType.For("newThing")), typeof(Rating[]) },
        { typeof(List<>).MakeGenericType(ModelType.For("newThing")), typeof(List<Rating>) },
        { ModelType.For("newThing").MakeArrayType(), typeof(Rating[]) },
    };

    [Theory]
    [MemberData(nameof(ListsOfModels), DisableDiscoveryEnumeration = true)]
    public void AListOfModels_HasTheSameType_BeforeAndAfterTheModelIsCompiled(Type wrapped, Type empty)
    {
        _innerConverter.ValueType = wrapped;
        _innerConverter.NoValue = () => null;
        var (converter, outer) = Create();

        Assert.Same(wrapped, converter.GetPropertyValueType(outer));

        _modelTypes["newThing"] = typeof(Rating);
        object? inter = converter.ConvertSourceToIntermediate(_owner, outer, """{"hasValue":true}""", false);
        Assert.IsType(empty, converter.ConvertIntermediateToObject(_owner, outer, PropertyCacheLevel.Element, inter, false));

        var (afterRebuilding, outerAfterRebuilding) = Create();
        Assert.Same(wrapped, afterRebuilding.GetPropertyValueType(outerAfterRebuilding));
    }

    [Fact]
    public void ASingleModelWhoseConverterGivesNullForNoValue_IsOptional_BeforeTheModelIsCompiled()
    {
        _innerConverter.ValueType = ModelType.For("newThing");
        _innerConverter.NoValue = () => null;
        var (converter, outer) = Create();

        Type type = converter.GetPropertyValueType(outer);

        Assert.Equal(typeof(Optional<>), type.GetGenericTypeDefinition());
        Assert.Same(_innerConverter.ValueType, type.GetGenericArguments()[0]);
    }

    // A collection with state of its own, which an empty instance couldn't fill in.
    private sealed class Gallery(string title) : List<Rating>
    {
        public string Title => title;
    }

    [Fact]
    public void AnotherCollectionWhoseConverterGivesNullForNoValue_IsOptional()
    {
        _innerConverter.ValueType = typeof(Gallery);
        var (converter, outer) = Create();

        Assert.Equal(typeof(Optional<Gallery>), converter.GetPropertyValueType(outer));
    }

    [Fact]
    public void ATypeWhoseConverterThrowsForNoValue_IsOptional()
    {
        _innerConverter.ValueType = typeof(Rating);
        _innerConverter.NoValue = () => throw new InvalidOperationException("Needs a real page");
        var (converter, outer) = Create();

        Assert.Equal(typeof(Optional<Rating>), converter.GetPropertyValueType(outer));
    }

    [Theory]
    [InlineData(typeof(DateTime), typeof(Optional<DateTime>))]
    [InlineData(typeof(DateTimeOffset?), typeof(Optional<DateTimeOffset?>))]
    [InlineData(typeof(DateOnly), typeof(Optional<DateOnly>))]
    [InlineData(typeof(TimeSpan), typeof(Optional<TimeSpan>))]
    public void Dates_HaveNoEmptyValue_EvenWhenTheirConverterGivesOne(Type wrapped, Type expected)
    {
        // Umbraco's date converter gives DateTime.MinValue for no value, which looks like a real date.
        _innerConverter.ValueType = wrapped;
        _innerConverter.NoValue = () => DateTime.MinValue;
        var (converter, outer) = Create();

        Assert.Equal(expected, converter.GetPropertyValueType(outer));
    }

    [Fact]
    public void AProviderCanTakeAwayAConvertersEmptyValue()
    {
        _innerConverter.ValueType = typeof(Rating);
        _innerConverter.NoValue = () => Rating.None;
        var (converter, outer) = Create(providers: new NoEmptyRating());

        Assert.Equal(typeof(Optional<Rating>), converter.GetPropertyValueType(outer));
    }

    private sealed class NoEmptyRating : IOptionalityEmptyValueProvider
    {
        public bool? HasEmptyValue(IPublishedPropertyType wrapped, Type type) => type == typeof(Rating) ? false : null;

        public object GetEmptyValue(IPublishedPropertyType wrapped, Type type) => throw new NotSupportedException();
    }

    [Fact]
    public void AProviderCanMatchTheWrappedEditor()
    {
        var (converter, outer) = Create(providers: new NoEmptyValueForTheInnerEditor());

        Assert.Equal(typeof(Optional<string>), converter.GetPropertyValueType(outer));
    }

    private sealed class NoEmptyValueForTheInnerEditor : IOptionalityEmptyValueProvider
    {
        public bool? HasEmptyValue(IPublishedPropertyType wrapped, Type type) =>
            wrapped.EditorAlias == InnerEditorAlias ? false : null;

        public object GetEmptyValue(IPublishedPropertyType wrapped, Type type) => throw new NotSupportedException();
    }

    /// <summary>Asks at each level until one answers, as Umbraco's <c>PublishedProperty.HasValue</c> does.</summary>
    private bool HasValue(object? source, bool innerExists = true, bool alwaysReturnOptional = false)
    {
        var (converter, outer) = Create(innerExists, alwaysReturnOptional);
        if (converter.IsValue(source, PropertyValueLevel.Source) is bool fromSource)
        {
            return fromSource;
        }

        object? inter = converter.ConvertSourceToIntermediate(_owner, outer, source, false);
        if (converter.IsValue(inter, PropertyValueLevel.Inter) is bool fromInter)
        {
            return fromInter;
        }

        object? value = converter.ConvertIntermediateToObject(_owner, outer, PropertyCacheLevel.Element, inter, false);
        return converter.IsValue(value, PropertyValueLevel.Object) ?? false;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("""{"hasValue":false}""")]
    [InlineData("""{"hasValue":false,"value":"draft"}""")]
    public void HasValue_IsFalse_WhenNotSet(string? source)
    {
        Assert.False(HasValue(source));
        Assert.False(HasValue(source, alwaysReturnOptional: true));
        Assert.Equal(0, _innerConverter.SourceCalls);
    }

    [Theory]
    [InlineData(typeof(string))]
    [InlineData(typeof(bool))]
    [InlineData(typeof(int))]
    [InlineData(typeof(IEnumerable<Link>))]
    [InlineData(typeof(Link))]
    [InlineData(typeof(DateTime))]
    public void HasValue_IsTrue_WhenSetToNothing(Type wrapped)
    {
        _innerConverter.ValueType = wrapped;

        Assert.True(HasValue("""{"hasValue":true}"""));
        Assert.True(HasValue("""{"hasValue":true,"value":null}"""));
        Assert.True(HasValue("""{"hasValue":true}""", alwaysReturnOptional: true));
    }

    [Theory]
    [InlineData("""{"hasValue":true,"value":"hello"}""")]
    [InlineData("""{"hasValue":true,"value":"throw"}""")]
    // Saved before the switch to Optionality.
    [InlineData("Some text")]
    [InlineData(0)]
    public void HasValue_IsTrue_WhenSet(object source)
    {
        Assert.True(HasValue(source));
    }

    [Fact]
    public void HasValue_IsFalse_WhenTheWrappedDataTypeIsMissing()
    {
        Assert.False(HasValue("""{"hasValue":true,"value":"hello"}""", innerExists: false));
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
