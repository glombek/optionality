using System.Collections;
using NSubstitute;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Core.Logging;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.ValueConverters;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Web;
using Umbraco.Cms.Infrastructure.DeliveryApi;
using Umbraco.Cms.Infrastructure.Serialization;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;
using UmbracoAliases = Umbraco.Cms.Core.Constants.PropertyEditors.Aliases;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>
/// Wrapped pickers, read with Umbraco's own converters: Media Picker, Multi URL Picker and Multinode
/// Treepicker. The stored values are what the backoffice saved for these pickers in the Demo, so
/// these check that each converter accepts the inner value the way Optionality hands it on (JSON
/// text for a list, the UDIs' text for a treepicker), and the types from the README's table.
/// </summary>
public class OptionalityValueConverterPickerTests
{
    private static readonly Guid InnerKey = Guid.NewGuid();
    private const int InnerId = 30;

    private static readonly Guid PageA = Guid.Parse("a79575c5-ce27-46fe-9895-3233fb0e6a12");
    private static readonly Guid PageB = Guid.Parse("a8beb0e5-10cd-4adf-b610-52ea3fd2c505");
    private static readonly Guid Harbour = Guid.Parse("267aa964-c74a-45be-a954-5b7321c125ef");
    private static readonly Guid Coffee = Guid.Parse("6ff350ef-3e5e-40ad-9f55-892b4f91dd51");

    private const string NotSet = """{"hasValue":false,"value":"umb://document/a79575c5ce2746fe98953233fb0e6a12"}""";
    private const string SetToNothing = """{"hasValue":true,"value":null}""";

    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();
    private readonly IPublishedContentTypeFactory _contentTypeFactory = Substitute.For<IPublishedContentTypeFactory>();
    private readonly IPublishedElement _owner = Substitute.For<IPublishedElement>();
    private readonly IPublishedContentCache _contentCache = Substitute.For<IPublishedContentCache>();
    private readonly IPublishedMediaCache _mediaCache = Substitute.For<IPublishedMediaCache>();
    private readonly IJsonSerializer _json = new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory());

    public OptionalityValueConverterPickerTests()
    {
        foreach ((Guid key, string name) in new[] { (PageA, "Coffee subscription"), (PageB, "Optionality Demo") })
        {
            IPublishedContent page = Published(key, name, PublishedItemType.Content);
            _contentCache.GetById(key).Returns(page);
            _contentCache.GetById(Arg.Any<bool>(), key).Returns(page);
        }

        foreach ((Guid key, string name) in new[] { (Harbour, "Harbour"), (Coffee, "Coffee") })
        {
            IPublishedContent media = Published(key, name, PublishedItemType.Media);
            _mediaCache.GetById(key).Returns(media);
            _mediaCache.GetById(Arg.Any<bool>(), key).Returns(media);
        }
    }

    private static IPublishedContent Published(Guid key, string name, PublishedItemType itemType)
    {
        IPublishedContent content = Substitute.For<IPublishedContent>();
        content.Key.Returns(key);
        content.Name.Returns(name);
        content.ItemType.Returns(itemType);
        IPublishedContentType contentType = Substitute.For<IPublishedContentType>();
        contentType.ItemType.Returns(itemType);
        content.ContentType.Returns(contentType);
        return content;
    }

    private IPropertyValueConverter MultiUrlPicker() => new MultiUrlPickerValueConverter(
        Substitute.For<IProfilingLogger>(),
        _json,
        Substitute.For<IPublishedUrlProvider>(),
        Substitute.For<IApiContentNameProvider>(),
        Substitute.For<IApiMediaUrlProvider>(),
        Substitute.For<IApiContentRouteBuilder>(),
        _contentCache,
        _mediaCache);

    private IPropertyValueConverter MediaPicker() => new MediaPickerWithCropsValueConverter(
        _mediaCache,
        Substitute.For<IPublishedUrlProvider>(),
        Substitute.For<IPublishedValueFallback>(),
        _json,
        Substitute.For<IApiMediaWithCropsBuilder>());

    private static IUmbracoContextAccessor UmbracoContextAccessor()
    {
        // The treepicker only looks content up inside a request.
        IUmbracoContextAccessor accessor = Substitute.For<IUmbracoContextAccessor>();
        IUmbracoContext context = Substitute.For<IUmbracoContext>();
        accessor.TryGetUmbracoContext(out Arg.Any<IUmbracoContext?>()).Returns(call =>
        {
            call[0] = context;
            return true;
        });
        return accessor;
    }

    private IPropertyValueConverter Treepicker() => new MultiNodeTreePickerValueConverter(
        UmbracoContextAccessor(),
        Substitute.For<IMemberService>(),
        Substitute.For<IApiContentBuilder>(),
        Substitute.For<IApiMediaBuilder>(),
        _contentCache,
        _mediaCache,
        Substitute.For<IPublishedMemberCache>());

    private (OptionalityValueConverter Converter, IPublishedPropertyType Outer) Create(string editorAlias, object configuration, IPropertyValueConverter inner)
    {
        IDataType innerDataType = Substitute.For<IDataType>();
        innerDataType.Id.Returns(InnerId);
        innerDataType.Key.Returns(InnerKey);
        _dataTypeService.GetAsync(InnerKey).Returns(innerDataType);
        InnerPropertyTypes.Setup(_contentTypeFactory, InnerId, editorAlias, configuration, [], inner);

        var outer = Substitute.For<IPublishedPropertyType>();
        outer.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        outer.Alias.Returns("picker");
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

    // Multi URL Picker

    private (OptionalityValueConverter, IPublishedPropertyType) MultiUrlPickerProperty(int maxNumber = 0) =>
        Create(UmbracoAliases.MultiUrlPicker, new MultiUrlPickerConfiguration { MaxNumber = maxNumber }, MultiUrlPicker());

    private const string TwoLinks = """
        {"hasValue":true,"value":[
          {"name":"Umbraco","target":"_blank","unique":null,"type":null,"udi":null,"url":"https://umbraco.com","queryString":null,"culture":null},
          {"name":"Our beans","target":null,"unique":null,"type":null,"udi":null,"url":"https://example.com/beans","queryString":null,"culture":null}]}
        """;

    [Fact]
    public void MultiUrlPicker_IsANullableListOfLinks()
    {
        var (converter, outer) = MultiUrlPickerProperty();

        Assert.Equal(typeof(IEnumerable<Link>), converter.GetPropertyValueType(outer));
    }

    [Fact]
    public void MultiUrlPicker_Set_GivesItsLinks()
    {
        var links = Assert.IsAssignableFrom<IEnumerable<Link>>(Convert(MultiUrlPickerProperty(), TwoLinks)).ToArray();

        Assert.Equal(["Umbraco", "Our beans"], links.Select(l => l.Name));
        Assert.Equal(["https://umbraco.com", "https://example.com/beans"], links.Select(l => l.Url));
        Assert.Equal("_blank", links[0].Target);
    }

    [Fact]
    public void MultiUrlPicker_SetToNothing_IsAnEmptyList()
    {
        var property = MultiUrlPickerProperty();

        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<Link>>(Convert(property, SetToNothing)));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable>(ConvertForDeliveryApi(property, SetToNothing)));
    }

    [Fact]
    public void MultiUrlPicker_NotSet_IsNull()
    {
        var property = MultiUrlPickerProperty();

        Assert.Null(Convert(property, NotSet));
        Assert.Null(ConvertForDeliveryApi(property, NotSet));
    }

    [Fact]
    public void SingleLink_IsAnOptionalLink()
    {
        var property = MultiUrlPickerProperty(maxNumber: 1);
        var (converter, outer) = property;

        Assert.Equal(typeof(Optional<Link>), converter.GetPropertyValueType(outer));
        Assert.Equal("Our beans", Assert.IsType<Optional<Link>>(Convert(property, """{"hasValue":true,"value":[{"name":"Our beans","url":"https://example.com/beans"}]}""")).Value?.Name);
        Assert.Equal(new Optional<Link>(null), Convert(property, SetToNothing));
        Assert.Null(Convert(property, NotSet));
    }

    [Fact]
    public void SingleLink_IsAListInTheDeliveryApi_SoSetToNothingIsEmpty()
    {
        var property = MultiUrlPickerProperty(maxNumber: 1);

        Assert.Empty(Assert.IsAssignableFrom<IEnumerable>(ConvertForDeliveryApi(property, SetToNothing)));
        Assert.Null(ConvertForDeliveryApi(property, NotSet));
    }

    // Media Picker

    private (OptionalityValueConverter, IPublishedPropertyType) MediaPickerProperty(bool multiple) =>
        Create(UmbracoAliases.MediaPicker3, new MediaPicker3Configuration { Multiple = multiple }, MediaPicker());

    private static string PickedMedia(params Guid[] media) =>
        $$"""{"hasValue":true,"value":[{{string.Join(',', media.Select(m => $$"""{"key":"{{Guid.NewGuid()}}","mediaKey":"{{m}}","mediaTypeAlias":"","crops":[],"focalPoint":null}"""))}}]}""";

    [Fact]
    public void MediaPicker_IsAnOptionalMediaWithCrops()
    {
        var property = MediaPickerProperty(multiple: false);
        var (converter, outer) = property;

        Assert.Equal(typeof(Optional<MediaWithCrops>), converter.GetPropertyValueType(outer));
        Assert.Equal(Coffee, Assert.IsType<Optional<MediaWithCrops>>(Convert(property, PickedMedia(Coffee))).Value?.Key);
        Assert.Equal(new Optional<MediaWithCrops>(null), Convert(property, SetToNothing));
        Assert.Null(Convert(property, NotSet));
    }

    [Fact]
    public void MediaPicker_IsAListInTheDeliveryApi_SoSetToNothingIsEmpty()
    {
        var property = MediaPickerProperty(multiple: false);

        Assert.Empty(Assert.IsAssignableFrom<IEnumerable>(ConvertForDeliveryApi(property, SetToNothing)));
        Assert.Null(ConvertForDeliveryApi(property, NotSet));
    }

    [Fact]
    public void MultipleMediaPicker_IsANullableListOfMediaWithCrops()
    {
        var property = MediaPickerProperty(multiple: true);
        var (converter, outer) = property;

        Assert.Equal(typeof(IEnumerable<MediaWithCrops>), converter.GetPropertyValueType(outer));
        Assert.Equal([Harbour, Coffee], Assert.IsAssignableFrom<IEnumerable<MediaWithCrops>>(Convert(property, PickedMedia(Harbour, Coffee))).Select(m => m.Key));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<MediaWithCrops>>(Convert(property, SetToNothing)));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable>(ConvertForDeliveryApi(property, SetToNothing)));
        Assert.Null(Convert(property, NotSet));
        Assert.Null(ConvertForDeliveryApi(property, NotSet));
    }

    // Multinode Treepicker

    private (OptionalityValueConverter, IPublishedPropertyType) TreepickerProperty(int maxNumber = 0) =>
        Create(
            UmbracoAliases.MultiNodeTreePicker,
            new MultiNodePickerConfiguration { MaxNumber = maxNumber, TreeSource = new MultiNodePickerConfigurationTreeSource { ObjectType = "content" } },
            Treepicker());

    private const string TwoPages = """{"hasValue":true,"value":"umb://document/a79575c5ce2746fe98953233fb0e6a12,umb://document/a8beb0e510cd4adfb61052ea3fd2c505"}""";

    [Fact]
    public void Treepicker_IsANullableListOfContent()
    {
        var property = TreepickerProperty();
        var (converter, outer) = property;

        Assert.Equal(typeof(IEnumerable<IPublishedContent>), converter.GetPropertyValueType(outer));
        Assert.Equal(["Coffee subscription", "Optionality Demo"], Assert.IsAssignableFrom<IEnumerable<IPublishedContent>>(Convert(property, TwoPages)).Select(p => p.Name));
    }

    [Fact]
    public void Treepicker_SetToNothing_IsAnEmptyList()
    {
        var property = TreepickerProperty();

        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<IPublishedContent>>(Convert(property, SetToNothing)));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable>(ConvertForDeliveryApi(property, SetToNothing)));
    }

    [Fact]
    public void Treepicker_NotSet_IsNull()
    {
        var property = TreepickerProperty();

        Assert.Null(Convert(property, NotSet));
        Assert.Null(ConvertForDeliveryApi(property, NotSet));
    }

    [Fact]
    public void SingleNodeTreepicker_IsAnOptionalContent()
    {
        var property = TreepickerProperty(maxNumber: 1);
        var (converter, outer) = property;

        Assert.Equal(typeof(Optional<IPublishedContent>), converter.GetPropertyValueType(outer));
        Assert.Equal("Coffee subscription", Assert.IsType<Optional<IPublishedContent>>(Convert(property, """{"hasValue":true,"value":"umb://document/a79575c5ce2746fe98953233fb0e6a12"}""")).Value?.Name);
        Assert.Equal(new Optional<IPublishedContent>(null), Convert(property, SetToNothing));
        Assert.Null(Convert(property, NotSet));
    }
}
