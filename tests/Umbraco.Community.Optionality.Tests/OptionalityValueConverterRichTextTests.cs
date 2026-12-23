using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Umbraco.Cms.Core.Blocks;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Blocks;
using Umbraco.Cms.Core.Models.DeliveryApi;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.ValueConverters;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Core.Templates;
using Umbraco.Cms.Infrastructure.Serialization;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;
using UmbracoAliases = Umbraco.Cms.Core.Constants.PropertyEditors.Aliases;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>
/// Wrapped Rich Text with a block in it, read with Umbraco's own Rich Text converter, which renders the
/// block with its partial view. Rich Text is an <c>IHtmlEncodedString?</c>: <c>null</c> when not set,
/// and empty when set to nothing (#10).
/// </summary>
public class OptionalityValueConverterRichTextTests
{
    private static readonly Guid InnerKey = Guid.NewGuid();
    private static readonly Guid CalloutKey = Guid.NewGuid();
    private static readonly Guid BlockKey = Guid.NewGuid();
    private const int InnerId = 41;

    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();
    private readonly IPublishedContentTypeFactory _contentTypeFactory = Substitute.For<IPublishedContentTypeFactory>();
    private readonly IPublishedElement _owner = Substitute.For<IPublishedElement>();
    private readonly ListLogger<OptionalityValueConverter> _log = new();
    private readonly IJsonSerializer _json = new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory());

    /// <summary>Rich Text with a callout block between two paragraphs, as the Rich Text editor stores it.</summary>
    private static readonly string RichTextWithBlock = new JsonObject
    {
        ["markup"] = $"<p>Before</p><umb-rte-block data-content-key=\"{BlockKey}\"><!--Umbraco-Block--></umb-rte-block><p>After</p>",
        ["blocks"] = new JsonObject
        {
            ["layout"] = new JsonObject { [UmbracoAliases.RichText] = new JsonArray(new JsonObject { ["contentKey"] = BlockKey }) },
            ["contentData"] = new JsonArray(new JsonObject
            {
                ["key"] = BlockKey,
                ["contentTypeKey"] = CalloutKey,
                ["values"] = new JsonArray(new JsonObject { ["alias"] = "heading", ["value"] = "A callout" }),
            }),
            ["settingsData"] = new JsonArray(),
            ["expose"] = new JsonArray(new JsonObject { ["contentKey"] = BlockKey, ["culture"] = null, ["segment"] = null }),
        },
    }.ToJsonString();

    private const string RenderedBlock = "<aside>A callout</aside>";

    /// <summary>
    /// The two ways the envelope holds rich text: as JSON text, as the backoffice saves it (Rich Text's value
    /// type is text), and as a JSON object, as a value set from code may be.
    /// </summary>
    public static TheoryData<string> Stored => new()
    {
        new JsonObject { ["hasValue"] = true, ["value"] = RichTextWithBlock }.ToJsonString(),
        new JsonObject { ["hasValue"] = true, ["value"] = JsonNode.Parse(RichTextWithBlock) }.ToJsonString(),
    };

    private (OptionalityValueConverter Converter, IPublishedPropertyType Outer) Create()
    {
        IDataType innerDataType = Substitute.For<IDataType>();
        innerDataType.Id.Returns(InnerId);
        innerDataType.Key.Returns(InnerKey);
        _dataTypeService.GetAsync(InnerKey).Returns(innerDataType);
        var configuration = new RichTextConfiguration
        {
            Blocks = [new RichTextConfiguration.RichTextBlockConfiguration { ContentElementTypeKey = CalloutKey }],
        };
        InnerPropertyTypes.Setup(_contentTypeFactory, InnerId, UmbracoAliases.RichText, configuration, [], RichTextConverter());

        IPublishedContentType ownerType = Substitute.For<IPublishedContentType>();
        ownerType.Variations.Returns(ContentVariation.Nothing);
        _owner.ContentType.Returns(ownerType);

        var outer = Substitute.For<IPublishedPropertyType>();
        outer.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        outer.Alias.Returns("richText");
        outer.ContentType.Returns(Substitute.For<IPublishedContentType>());
        outer.Variations.Returns(ContentVariation.Nothing);
        outer.DataType.Returns(new PublishedDataType(
            10,
            Constants.PropertyEditors.OptionalityAlias,
            "Umbraco.Community.Optionality.PropertyEditorUi",
            new Lazy<object?>(() => new OptionalityConfiguration { InnerDataTypeKey = InnerKey })));

        return (TestConverters.Create(_dataTypeService, _contentTypeFactory, _log), outer);
    }

    /// <summary>
    /// Umbraco's Rich Text converter, with its block rendering. The callout element is built by a stand-in
    /// for the published cache, and its partial view by a stand-in for the view engine.
    /// </summary>
    private RteBlockRenderingValueConverter RichTextConverter()
    {
        // Without a compiled model, as Umbraco's model factory gives for an element type without one.
        IPublishedModelFactory models = Substitute.For<IPublishedModelFactory>();
        models.GetModelType(Arg.Any<string>()).Returns(typeof(IPublishedElement));

        IPublishedPropertyType heading = Substitute.For<IPublishedPropertyType>();
        heading.Alias.Returns("heading");
        heading.Variations.Returns(ContentVariation.Nothing);
        IPublishedContentType callout = Substitute.For<IPublishedContentType>();
        callout.Key.Returns(CalloutKey);
        callout.Alias.Returns("callout");
        callout.IsElement.Returns(true);
        callout.ItemType.Returns(PublishedItemType.Element);
        callout.Variations.Returns(ContentVariation.Nothing);
        callout.PropertyTypes.Returns([heading]);
        IPublishedContentTypeCache contentTypes = Substitute.For<IPublishedContentTypeCache>();
        contentTypes.Get(Arg.Any<PublishedItemType>(), CalloutKey).Returns(callout);

        IPublishedElement element = Substitute.For<IPublishedElement>();
        element.Key.Returns(BlockKey);
        element.ContentType.Returns(callout);
        IBlockElementService elements = Substitute.For<IBlockElementService>();
        elements.BuildElementAsync(Arg.Any<BlockItemData>(), Arg.Any<bool?>()).Returns(element);

        IPartialViewBlockEngine views = Substitute.For<IPartialViewBlockEngine>();
        views.ExecuteAsync(Arg.Is<IBlockReference<IPublishedElement, IPublishedElement>>(b => b.ContentKey == BlockKey)).Returns(RenderedBlock);

        ILanguageService languages = Substitute.For<ILanguageService>();
        languages.GetDefaultIsoCodeAsync().Returns("en-US");
        IVariationContextAccessor variationContext = Substitute.For<IVariationContextAccessor>();
        var variance = new BlockEditorVarianceHandler(languages, Substitute.For<IContentTypeService>(), variationContext);

        IApiRichTextMarkupParser apiMarkup = Substitute.For<IApiRichTextMarkupParser>();
        apiMarkup.Parse(Arg.Any<string>()).Returns(call => call.Arg<string>());
        IApiElementBuilder apiElements = Substitute.For<IApiElementBuilder>();
        IOptionsMonitor<DeliveryApiSettings> deliveryApi = Substitute.For<IOptionsMonitor<DeliveryApiSettings>>();
        deliveryApi.CurrentValue.Returns(new DeliveryApiSettings());

        IPublishedUrlProvider urls = Substitute.For<IPublishedUrlProvider>();
        IOptionsMonitor<ContentSettings> contentSettings = Substitute.For<IOptionsMonitor<ContentSettings>>();
        contentSettings.CurrentValue.Returns(new ContentSettings());
        return new RteBlockRenderingValueConverter(
            new HtmlLocalLinkParser(urls),
            new HtmlUrlParser(
                contentSettings,
                NullLogger<HtmlUrlParser>.Instance,
                Substitute.For<Umbraco.Cms.Core.Logging.IProfilingLogger>(),
                Substitute.For<Umbraco.Cms.Core.IO.IIOHelper>()),
            ImageSourceParser(),
            Substitute.For<IApiRichTextElementParser>(),
            apiMarkup,
            views,
            new BlockEditorConverter(contentTypes, models, variationContext, variance, elements),
            _json,
            apiElements,
            new RichTextBlockPropertyValueConstructorCache(),
            NullLogger<RteBlockRenderingValueConverter>.Instance,
            variationContext,
            variance,
            deliveryApi,
            languages,
            Substitute.For<IPropertyRenderingContextAccessor>());
    }

    /// <summary>
    /// Umbraco's image source parser. Later Umbraco 18 versions add a parameter to its constructor (an image
    /// URL token generator, which the older constructor gets from the service provider), so this uses the
    /// constructor without <c>[Obsolete]</c>, with stand-ins for anything but the media URL lookup.
    /// </summary>
    private static HtmlImageSourceParser ImageSourceParser()
    {
        Func<Guid, string> mediaUrl = _ => string.Empty;
        ConstructorInfo constructor = typeof(HtmlImageSourceParser).GetConstructors()
            .Where(c => c.GetCustomAttribute<ObsoleteAttribute>() is null && c.GetParameters()[0].ParameterType == typeof(Func<Guid, string>))
            .Single();
        object[] arguments = constructor.GetParameters()
            .Select(p => p.ParameterType == typeof(Func<Guid, string>) ? mediaUrl : Substitute.For([p.ParameterType], []))
            .ToArray();
        return (HtmlImageSourceParser)constructor.Invoke(arguments);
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

    [Fact]
    public void RichText_IsANullableHtmlEncodedString()
    {
        var (converter, outer) = Create();

        Assert.Equal(typeof(IHtmlEncodedString), converter.GetPropertyValueType(outer));
    }

    [Theory]
    [MemberData(nameof(Stored))]
    public void RichTextWithABlock_RendersTheBlockInPlace(string stored)
    {
        var property = Create();

        var html = Assert.IsAssignableFrom<IHtmlEncodedString>(Convert(property, stored));

        Assert.Empty(_log.Entries);
        Assert.Equal($"<p>Before</p>{RenderedBlock}<p>After</p>", html.ToHtmlString());
    }

    [Theory]
    [MemberData(nameof(Stored))]
    public void RichTextWithABlock_InTheDeliveryApi_IsTheMarkupAndTheBlock(string stored)
    {
        var property = Create();

        var model = Assert.IsType<RichTextModel>(ConvertForDeliveryApi(property, stored));

        Assert.Contains("<p>Before</p>", model.Markup);
        ApiBlockItem block = Assert.Single(model.Blocks);
        Assert.Null(block.Settings);
    }

    [Fact]
    public void RichText_SetToNothing_IsEmpty()
    {
        var property = Create();

        var html = Assert.IsAssignableFrom<IHtmlEncodedString>(Convert(property, """{"hasValue":true,"value":null}"""));

        Assert.Equal(string.Empty, html.ToHtmlString());
    }

    [Fact]
    public void RichText_NotSet_IsNull()
    {
        var property = Create();
        string notSet = new JsonObject { ["hasValue"] = false, ["value"] = RichTextWithBlock }.ToJsonString();

        Assert.Null(Convert(property, notSet));
        Assert.Null(ConvertForDeliveryApi(property, notSet));
    }
}
