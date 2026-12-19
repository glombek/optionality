using System.Collections;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Core.Logging;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.DeliveryApi;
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

    // Set to nothing as a cleared picker stores it inside the envelope: an empty list for the Media
    // and Multi URL Pickers, and empty text for the Multinode Treepicker.
    private const string ClearedList = """{"hasValue":true,"value":[]}""";
    private const string ClearedText = """{"hasValue":true,"value":""}""";

    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();
    private readonly IPublishedContentTypeFactory _contentTypeFactory = Substitute.For<IPublishedContentTypeFactory>();
    private readonly IPublishedElement _owner = Substitute.For<IPublishedElement>();
    private readonly IPublishedContentCache _contentCache = Substitute.For<IPublishedContentCache>();
    private readonly IPublishedMediaCache _mediaCache = Substitute.For<IPublishedMediaCache>();
    private readonly IJsonSerializer _json = new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory());
    private readonly IPublishedUrlProvider _urlProvider = Substitute.For<IPublishedUrlProvider>();
    private readonly IApiContentRouteBuilder _apiContentRouteBuilder = Substitute.For<IApiContentRouteBuilder>();
    private readonly IApiMediaUrlProvider _apiMediaUrlProvider = Substitute.For<IApiMediaUrlProvider>();
    private readonly IApiContentNameProvider _apiContentNameProvider = Substitute.For<IApiContentNameProvider>();

    public OptionalityValueConverterPickerTests()
    {
        foreach ((Guid key, string name) in new[] { (PageA, "Coffee subscription"), (PageB, "Optionality Demo") })
        {
            IPublishedContent page = Published(key, name, PublishedItemType.Content);
            _contentCache.GetById(key).Returns(page);
            _contentCache.GetById(Arg.Any<bool>(), key).Returns(page);
            string url = key == PageA ? "/coffee-subscription/" : "/";
            _urlProvider.GetUrl(page, Arg.Any<UrlMode>(), Arg.Any<string?>(), Arg.Any<Uri?>()).Returns(url);
            _apiContentRouteBuilder.Build(page, Arg.Any<string?>()).Returns(new ApiContentRoute(url, new ApiContentStartItem(PageB, "optionality-demo")));
        }

        foreach ((Guid key, string name) in new[] { (Harbour, "Harbour"), (Coffee, "Coffee") })
        {
            IPublishedContent media = Published(key, name, PublishedItemType.Media);
            _mediaCache.GetById(key).Returns(media);
            _mediaCache.GetById(Arg.Any<bool>(), key).Returns(media);
            _apiMediaUrlProvider.GetUrl(media).Returns($"/media/{name.ToLowerInvariant()}.jpg");
        }

        _apiContentNameProvider.GetName(Arg.Any<IPublishedContent>()).Returns(call => call.Arg<IPublishedContent>().Name);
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
        _urlProvider,
        _apiContentNameProvider,
        _apiMediaUrlProvider,
        _apiContentRouteBuilder,
        _contentCache,
        _mediaCache);

    private IPropertyValueConverter MediaPicker() => new MediaPickerWithCropsValueConverter(
        _mediaCache,
        _urlProvider,
        Substitute.For<IPublishedValueFallback>(),
        _json,
        ApiMediaWithCropsBuilder());

#if UMBRACO_19_OR_GREATER
    // Umbraco 19 has separate editors for a single link and a single media item.

    private IPropertyValueConverter SingleUrlPicker() => new SingleUrlPickerValueConverter(
        Substitute.For<IProfilingLogger>(),
        _json,
        _urlProvider,
        _apiContentNameProvider,
        _apiMediaUrlProvider,
        _apiContentRouteBuilder,
        _contentCache,
        _mediaCache);

    private IPropertyValueConverter SingleMediaPicker() => new SingleMediaPickerValueConverter(
        _mediaCache,
        _urlProvider,
        Substitute.For<IPublishedValueFallback>(),
        _json,
        ApiMediaWithCropsBuilder());
#endif

    /// <summary>
    /// Umbraco's own Delivery API media builders. ApiMediaWithCropsBuilder is internal, so it's made by
    /// reflection; it builds on the public ApiMediaBuilder, which reads the media's name and URL from
    /// the providers set up above.
    /// </summary>
    private IApiMediaWithCropsBuilder ApiMediaWithCropsBuilder()
    {
        IPublishedValueFallback fallback = Substitute.For<IPublishedValueFallback>();
        var mediaBuilder = new ApiMediaBuilder(_apiContentNameProvider, _apiMediaUrlProvider, fallback, Substitute.For<IOutputExpansionStrategyAccessor>());
        Type type = typeof(SystemTextJsonSerializer).Assembly.GetType("Umbraco.Cms.Infrastructure.DeliveryApi.ApiMediaWithCropsBuilder", throwOnError: true)!;
        return (IApiMediaWithCropsBuilder)Activator.CreateInstance(type, mediaBuilder, fallback)!;
    }

    private static IUmbracoContextAccessor UmbracoContextAccessor(bool inRequest)
    {
        // The treepicker only looks content up inside a request.
        IUmbracoContextAccessor accessor = Substitute.For<IUmbracoContextAccessor>();
        IUmbracoContext context = Substitute.For<IUmbracoContext>();
        accessor.TryGetUmbracoContext(out Arg.Any<IUmbracoContext?>()).Returns(call =>
        {
            call[0] = inRequest ? context : null;
            return inRequest;
        });
        return accessor;
    }

    private IPropertyValueConverter Treepicker(bool inRequest = true) => new MultiNodeTreePickerValueConverter(
        UmbracoContextAccessor(inRequest),
        Substitute.For<IMemberService>(),
        Substitute.For<IApiContentBuilder>(),
        Substitute.For<IApiMediaBuilder>(),
        _contentCache,
        _mediaCache,
        Substitute.For<IPublishedMemberCache>());

    private (OptionalityValueConverter Converter, IPublishedPropertyType Outer) Create(
        string editorAlias,
        object configuration,
        IPropertyValueConverter inner,
        ILogger<OptionalityValueConverter>? logger = null)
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

        return (TestConverters.Create(_dataTypeService, _contentTypeFactory, logger ?? NullLogger<OptionalityValueConverter>.Instance), outer);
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
#if UMBRACO_19_OR_GREATER
        maxNumber == 1
            ? Create(UmbracoAliases.SingleUrlPicker, new MultiUrlPickerConfiguration(), SingleUrlPicker())
            :
#endif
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

    // What the backoffice stores for a link to a page: its key and UDI, and no URL, which comes from
    // the page when it's read.
    private const string PageLink = """
        {"hasValue":true,"value":[
          {"name":"Our subscription","target":null,"unique":"a79575c5-ce27-46fe-9895-3233fb0e6a12","type":"document","udi":"umb://document/a79575c5ce2746fe98953233fb0e6a12","url":null,"queryString":"?plan=monthly","culture":null}]}
        """;

    [Fact]
    public void MultiUrlPicker_PageLink_GetsItsUrlFromThePage()
    {
        var link = Assert.Single(Assert.IsAssignableFrom<IEnumerable<Link>>(Convert(MultiUrlPickerProperty(), PageLink)));

        Assert.Equal("Our subscription", link.Name);
        Assert.Equal(LinkType.Content, link.Type);
        Assert.Equal("/coffee-subscription/?plan=monthly", link.Url);
        Assert.Equal(PageA, Assert.IsType<GuidUdi>(link.Udi).Guid);
    }

    [Fact]
    public void MultiUrlPicker_PageLink_InTheDeliveryApi_IsAContentLinkWithItsRoute()
    {
        var link = Assert.Single(Assert.IsAssignableFrom<IEnumerable<ApiLink>>(ConvertForDeliveryApi(MultiUrlPickerProperty(), PageLink)));

        Assert.Equal(LinkType.Content, link.LinkType);
        Assert.Equal(PageA, link.DestinationId);
        Assert.Equal("/coffee-subscription/", link.Route?.Path);
        Assert.Equal("?plan=monthly", link.QueryString);
    }

    [Fact]
    public void MultiUrlPicker_Set_InTheDeliveryApi_GivesItsLinks()
    {
        var links = Assert.IsAssignableFrom<IEnumerable<ApiLink>>(ConvertForDeliveryApi(MultiUrlPickerProperty(), TwoLinks)).ToArray();

        Assert.Equal(["Umbraco", "Our beans"], links.Select(l => l.Title));
        Assert.Equal(["https://umbraco.com", "https://example.com/beans"], links.Select(l => l.Url));
        Assert.All(links, l => Assert.Equal(LinkType.External, l.LinkType));
    }

    [Fact]
    public void MultiUrlPicker_Cleared_IsAnEmptyList()
    {
        // A picker cleared in the backoffice stores an empty list inside the envelope, not null.
        var property = MultiUrlPickerProperty();

        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<Link>>(Convert(property, ClearedList)));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable>(ConvertForDeliveryApi(property, ClearedList)));
    }

    [Fact]
    public void SingleLink_Cleared_IsAnOptionalHoldingNull()
    {
        var property = MultiUrlPickerProperty(maxNumber: 1);

        Assert.Equal(new Optional<Link>(null), Convert(property, ClearedList));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable>(ConvertForDeliveryApi(property, ClearedList)));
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
#if UMBRACO_19_OR_GREATER
        !multiple
            ? Create(UmbracoAliases.SingleMediaPicker, new MediaPicker3Configuration(), SingleMediaPicker())
            :
#endif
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
    public void MediaPicker_Set_InTheDeliveryApi_IsAListHoldingTheMedia()
    {
        var media = Assert.Single(Assert.IsAssignableFrom<IEnumerable<IApiMediaWithCrops>>(ConvertForDeliveryApi(MediaPickerProperty(multiple: false), PickedMedia(Coffee))));

        Assert.Equal(Coffee, media.Id);
        Assert.Equal("Coffee", media.Name);
        Assert.Equal("/media/coffee.jpg", media.Url);
    }

    [Fact]
    public void MultipleMediaPicker_Set_InTheDeliveryApi_GivesTheMedia()
    {
        var media = Assert.IsAssignableFrom<IEnumerable<IApiMediaWithCrops>>(ConvertForDeliveryApi(MediaPickerProperty(multiple: true), PickedMedia(Harbour, Coffee))).ToArray();

        Assert.Equal([Harbour, Coffee], media.Select(m => m.Id));
        Assert.Equal(["/media/harbour.jpg", "/media/coffee.jpg"], media.Select(m => m.Url));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MediaPicker_Cleared_IsSetToNothing(bool multiple)
    {
        var property = MediaPickerProperty(multiple);

        object? value = Convert(property, ClearedList);
        if (multiple)
        {
            Assert.Empty(Assert.IsAssignableFrom<IEnumerable<MediaWithCrops>>(value));
        }
        else
        {
            Assert.Equal(new Optional<MediaWithCrops>(null), value);
        }

        Assert.Empty(Assert.IsAssignableFrom<IEnumerable>(ConvertForDeliveryApi(property, ClearedList)));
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

    private (OptionalityValueConverter, IPublishedPropertyType) TreepickerProperty(
        int maxNumber = 0,
        bool inRequest = true,
        ILogger<OptionalityValueConverter>? logger = null) =>
        Create(
            UmbracoAliases.MultiNodeTreePicker,
            new MultiNodePickerConfiguration { MaxNumber = maxNumber, TreeSource = new MultiNodePickerConfigurationTreeSource { ObjectType = "content" } },
            Treepicker(inRequest),
            logger);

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
    public void Treepicker_Cleared_IsAnEmptyList()
    {
        // A cleared treepicker stores empty text inside the envelope.
        var property = TreepickerProperty();

        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<IPublishedContent>>(Convert(property, ClearedText)));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable>(ConvertForDeliveryApi(property, ClearedText)));
    }

    [Fact]
    public void SingleNodeTreepicker_Cleared_IsAnOptionalHoldingNull()
    {
        Assert.Equal(new Optional<IPublishedContent>(null), Convert(TreepickerProperty(maxNumber: 1), ClearedText));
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

    [Fact]
    public void SingleNodeTreepicker_OutsideARequest_IsSetToNothing_AndLogsAWarning()
    {
        // Outside a request (e.g. a background job), Umbraco's treepicker gives back its UDIs rather
        // than content, which isn't the IPublishedContent its type says. That's a conversion failure
        // like any other: still set, but to nothing.
        var logger = new ListLogger<OptionalityValueConverter>();
        var property = TreepickerProperty(maxNumber: 1, inRequest: false, logger: logger);

        Assert.Equal(new Optional<IPublishedContent>(null), Convert(property, """{"hasValue":true,"value":"umb://document/a79575c5ce2746fe98953233fb0e6a12"}"""));
        var warning = Assert.Single(logger.Entries);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Warning, warning.Level);
        Assert.Contains("Udi[]", warning.Message);
    }
}
