using System.Text.Json.Nodes;
using NSubstitute;
using Umbraco.Cms.Core.Blocks;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Core.Logging;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Blocks;
using Umbraco.Cms.Core.Models.DeliveryApi;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.ValueConverters;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.PropertyEditors.ValueConverters;
using Umbraco.Cms.Infrastructure.Serialization;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;
using UmbracoAliases = Umbraco.Cms.Core.Constants.PropertyEditors.Aliases;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>
/// Wrapped Block List, Block Grid and Single Block, read with Umbraco's own block converters, whose blocks
/// are the element types' compiled models, as Models Builder's are (#20). Block List and Block Grid are
/// <c>BlockListModel?</c> and <c>BlockGridModel?</c>: <c>null</c> when not set, and Umbraco's empty model
/// when set to nothing. A Single Block has no empty value, so it's an <c>Optional&lt;BlockListItem&gt;</c> (#10).
/// </summary>
public class OptionalityValueConverterBlockTests
{
    private static readonly Guid InnerKey = Guid.NewGuid();
    private static readonly Guid TextTypeKey = Guid.NewGuid();
    private static readonly Guid QuoteTypeKey = Guid.NewGuid();
    private static readonly Guid SectionTypeKey = Guid.NewGuid();
    private static readonly Guid SettingsTypeKey = Guid.NewGuid();
    private static readonly Guid AreaKey = Guid.NewGuid();
    private static readonly Guid FirstKey = Guid.NewGuid();
    private static readonly Guid SecondKey = Guid.NewGuid();
    private static readonly Guid SectionKey = Guid.NewGuid();
    private static readonly Guid InAreaKey = Guid.NewGuid();
    private static readonly Guid SettingsKey = Guid.NewGuid();
    private const int InnerId = 42;

    /// <summary>Each block's element type.</summary>
    private static readonly Dictionary<Guid, Guid> BlockKeys = new()
    {
        [FirstKey] = TextTypeKey,
        [SecondKey] = QuoteTypeKey,
        [SectionKey] = SectionTypeKey,
        [InAreaKey] = TextTypeKey,
        [SettingsKey] = SettingsTypeKey,
    };

    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();
    private readonly IPublishedContentTypeFactory _contentTypeFactory = Substitute.For<IPublishedContentTypeFactory>();
    private readonly IPublishedElement _owner = Substitute.For<IPublishedElement>();
    private readonly ListLogger<OptionalityValueConverter> _log = new();
    private readonly IJsonSerializer _json = new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory());

    /// <summary>Each preview flag Umbraco's block converter built an element with.</summary>
    private readonly List<bool?> _previews = [];

    /// <summary>The text field each element was built with, by block key, for its model.</summary>
    private readonly Dictionary<Guid, string?> _texts = [];

    /// <summary>A compiled model for an element type with a text field, as Models Builder generates.</summary>
    public class TextBlock(IPublishedElement content, string? text) : PublishedElementModel(content, Substitute.For<IPublishedValueFallback>())
    {
        public string? Text { get; } = text;
    }

    /// <summary>A second element type's compiled model.</summary>
    public class QuoteBlock(IPublishedElement content, string? text) : PublishedElementModel(content, Substitute.For<IPublishedValueFallback>())
    {
        public string? Quote { get; } = text;
    }

    /// <summary>A Block Grid block with an area.</summary>
    public class SectionBlock(IPublishedElement content) : PublishedElementModel(content, Substitute.For<IPublishedValueFallback>());

    /// <summary>A settings element type's compiled model.</summary>
    public class BlockSettings(IPublishedElement content, string? text) : PublishedElementModel(content, Substitute.For<IPublishedValueFallback>())
    {
        public string? Theme { get; } = text;
    }

    private static readonly Dictionary<Guid, (string Alias, Type Model)> ElementTypes = new()
    {
        [TextTypeKey] = ("textBlock", typeof(TextBlock)),
        [QuoteTypeKey] = ("quoteBlock", typeof(QuoteBlock)),
        [SectionTypeKey] = ("sectionBlock", typeof(SectionBlock)),
        [SettingsTypeKey] = ("blockSettings", typeof(BlockSettings)),
    };

    private static JsonObject Block(Guid key, Guid contentTypeKey, string? text) => new()
    {
        ["key"] = key,
        ["contentTypeKey"] = contentTypeKey,
        ["values"] = text is null ? new JsonArray() : new JsonArray(new JsonObject { ["alias"] = "text", ["value"] = text }),
    };

    /// <summary>A block editor's value, as the backoffice saves it, with <paramref name="blocks"/> in this order at the root.</summary>
    private static JsonObject BlockValue(string editorAlias, JsonArray layout, params JsonObject[] blocks) => new()
    {
        ["layout"] = new JsonObject { [editorAlias] = layout },
        ["contentData"] = new JsonArray(blocks),
        ["settingsData"] = new JsonArray(),
        ["expose"] = new JsonArray(blocks.Select(b => (JsonNode)new JsonObject { ["contentKey"] = b["key"]!.GetValue<Guid>(), ["culture"] = null, ["segment"] = null }).ToArray()),
    };

    private static JsonArray Layout(params Guid[] keys) => new(keys.Select(k => (JsonNode)new JsonObject { ["contentKey"] = k }).ToArray());


    /// <summary>A text block with settings, then a quote block.</summary>
    private static JsonObject BlockListValue()
    {
        JsonObject value = BlockValue(
            UmbracoAliases.BlockList,
            Layout(FirstKey, SecondKey),
            Block(FirstKey, TextTypeKey, "A text block"),
            Block(SecondKey, QuoteTypeKey, "A quote block"));
        value["layout"]![UmbracoAliases.BlockList]![0]!["settingsKey"] = SettingsKey;
        value["settingsData"] = new JsonArray(Block(SettingsKey, SettingsTypeKey, "dark"));
        return value;
    }


    /// <summary>A Block Grid with a section block across the grid, holding a text block in its area, then a quote block.</summary>
    private static JsonObject BlockGridValue() => BlockValue(
        UmbracoAliases.BlockGrid,
        new JsonArray(
            new JsonObject
            {
                ["contentKey"] = SectionKey,
                ["columnSpan"] = 12,
                ["rowSpan"] = 1,
                ["areas"] = new JsonArray(new JsonObject
                {
                    ["key"] = AreaKey,
                    ["items"] = new JsonArray(new JsonObject { ["contentKey"] = InAreaKey, ["columnSpan"] = 6, ["rowSpan"] = 1, ["areas"] = new JsonArray() }),
                }),
            },
            new JsonObject { ["contentKey"] = SecondKey, ["columnSpan"] = 12, ["rowSpan"] = 1, ["areas"] = new JsonArray() }),
        Block(SectionKey, SectionTypeKey, null),
        Block(InAreaKey, TextTypeKey, "A text block in an area"),
        Block(SecondKey, QuoteTypeKey, "A quote block"));

    private static JsonObject SingleBlockValue() => BlockValue(
        UmbracoAliases.SingleBlock,
        Layout(SecondKey),
        Block(SecondKey, QuoteTypeKey, "A single quote block"));

    /// <summary>
    /// The two ways the envelope holds a block value: as a JSON object, as the backoffice saves it, and as
    /// JSON text, as a value saved before the property was wrapped, or set from code, may be.
    /// </summary>
    private static string Stored(JsonObject value, bool asText) =>
        new JsonObject { ["hasValue"] = true, ["value"] = asText ? value.ToJsonString() : value }.ToJsonString();

    private const string SetToNothing = """{"hasValue":true,"value":null}""";

    private (OptionalityValueConverter Converter, IPublishedPropertyType Outer) Create(string editorAlias)
    {
        IDataType innerDataType = Substitute.For<IDataType>();
        innerDataType.Id.Returns(InnerId);
        innerDataType.Key.Returns(InnerKey);
        _dataTypeService.GetAsync(InnerKey).Returns(innerDataType);

        BlockEditorConverter blocks = BlockEditorConverter(out var variationContext, out var variance, out var languages);
        (object configuration, IPropertyValueConverter converter) = editorAlias switch
        {
            UmbracoAliases.BlockList => ((object)new BlockListConfiguration
            {
                Blocks = [new() { ContentElementTypeKey = TextTypeKey, SettingsElementTypeKey = SettingsTypeKey }, new() { ContentElementTypeKey = QuoteTypeKey }],
            }, (IPropertyValueConverter)new BlockListPropertyValueConverter(
                Substitute.For<IProfilingLogger>(),
                blocks,
                Substitute.For<IContentTypeService>(),
                ApiElementBuilder(),
                _json,
                new BlockListPropertyValueConstructorCache(),
                variationContext,
                variance,
                languages,
                Substitute.For<IPropertyRenderingContextAccessor>())),
            UmbracoAliases.BlockGrid => (new BlockGridConfiguration
            {
                GridColumns = 12,
                Blocks =
                [
                    new()
                    {
                        ContentElementTypeKey = SectionTypeKey,
                        AllowAtRoot = true,
                        AreaGridColumns = 12,
                        Areas = [new() { Key = AreaKey, Alias = "main", ColumnSpan = 12, RowSpan = 1 }],
                    },
                    new() { ContentElementTypeKey = TextTypeKey, AllowAtRoot = true, AllowInAreas = true },
                    new() { ContentElementTypeKey = QuoteTypeKey, AllowAtRoot = true, AllowInAreas = true },
                ],
            }, new BlockGridPropertyValueConverter(
                Substitute.For<IProfilingLogger>(),
                blocks,
                _json,
                ApiElementBuilder(),
                new BlockGridPropertyValueConstructorCache(),
                variationContext,
                variance,
                languages,
                Substitute.For<IPropertyRenderingContextAccessor>())),
            _ => (new SingleBlockConfiguration
            {
                Blocks = [new() { ContentElementTypeKey = QuoteTypeKey }],
            }, new SingleBlockPropertyValueConverter(
                Substitute.For<IProfilingLogger>(),
                blocks,
                ApiElementBuilder(),
                _json,
                new BlockListPropertyValueConstructorCache(),
                variationContext,
                variance,
                languages,
                Substitute.For<IPropertyRenderingContextAccessor>())),
        };
        InnerPropertyTypes.Setup(_contentTypeFactory, InnerId, editorAlias, configuration, [], converter);

        IPublishedContentType ownerType = Substitute.For<IPublishedContentType>();
        ownerType.Variations.Returns(ContentVariation.Nothing);
        _owner.ContentType.Returns(ownerType);

        var outer = Substitute.For<IPublishedPropertyType>();
        outer.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        outer.Alias.Returns("blocks");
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
    /// Umbraco's block converter, which builds each block's element with a stand-in for the published cache,
    /// giving the element type's compiled model, as Umbraco's does with Models Builder's models.
    /// </summary>
    private BlockEditorConverter BlockEditorConverter(
        out IVariationContextAccessor variationContext,
        out BlockEditorVarianceHandler variance,
        out ILanguageService languages)
    {
        IPublishedModelFactory models = Substitute.For<IPublishedModelFactory>();
        models.GetModelType(Arg.Any<string>()).Returns(call => ElementTypes.Values.Single(t => t.Alias == call.Arg<string>()).Model);

        // Models Builder's factory: the element type's compiled model, wrapping the element.
        models.CreateModel(Arg.Any<IPublishedElement>()).Returns(call =>
        {
            IPublishedElement element = call.Arg<IPublishedElement>();
            string? text = _texts[element.Key];
            return ElementTypes[element.ContentType.Key].Model switch
            {
                Type t when t == typeof(TextBlock) => new TextBlock(element, text),
                Type t when t == typeof(QuoteBlock) => new QuoteBlock(element, text),
                Type t when t == typeof(BlockSettings) => new BlockSettings(element, text),
                _ => new SectionBlock(element),
            };
        });

        IPublishedContentTypeCache contentTypes = Substitute.For<IPublishedContentTypeCache>();
        Dictionary<Guid, IPublishedContentType> types = [];
        foreach ((Guid key, (string alias, _)) in ElementTypes)
        {
            IPublishedPropertyType text = Substitute.For<IPublishedPropertyType>();
            text.Alias.Returns("text");
            text.Variations.Returns(ContentVariation.Nothing);
            IPublishedContentType type = Substitute.For<IPublishedContentType>();
            type.Key.Returns(key);
            type.Alias.Returns(alias);
            type.IsElement.Returns(true);
            type.ItemType.Returns(PublishedItemType.Element);
            type.Variations.Returns(ContentVariation.Nothing);
            type.PropertyTypes.Returns([text]);
            contentTypes.Get(Arg.Any<PublishedItemType>(), key).Returns(type);
            types[key] = type;
        }

        // Each block's element, made before it's asked for, as NSubstitute can't set up a substitute while
        // another is being called.
        Dictionary<Guid, IPublishedElement> elementsByKey = [];
        foreach ((Guid key, Guid typeKey) in BlockKeys)
        {
            IPublishedElement element = Substitute.For<IPublishedElement>();
            element.Key.Returns(key);
            element.ContentType.Returns(types[typeKey]);
            elementsByKey[key] = element;
        }

        // Builds each block's element from its data, and its model with the model factory, as Umbraco's
        // published element service does, recording the preview flag it's given.
        IBlockElementService elements = Substitute.For<IBlockElementService>();
        elements.BuildElementAsync(Arg.Any<BlockItemData>(), Arg.Any<bool?>()).Returns(call =>
        {
            BlockItemData data = call.Arg<BlockItemData>();
            _previews.Add(call.Arg<bool?>());
            _texts[data.Key] = data.Values.SingleOrDefault(v => v.Alias == "text")?.Value as string;
            return Task.FromResult<IPublishedElement?>(models.CreateModel(elementsByKey[data.Key]));
        });

        languages = Substitute.For<ILanguageService>();
        languages.GetDefaultIsoCodeAsync().Returns("en-US");
        variationContext = Substitute.For<IVariationContextAccessor>();
        variance = new BlockEditorVarianceHandler(languages, Substitute.For<IContentTypeService>(), variationContext);
        return new BlockEditorConverter(contentTypes, models, variationContext, variance, elements);
    }

    /// <summary>A stand-in for the Delivery API's element builder, giving each element's key and type.</summary>
    private static IApiElementBuilder ApiElementBuilder()
    {
        IApiElementBuilder builder = Substitute.For<IApiElementBuilder>();
        builder.Build(Arg.Any<IPublishedElement>()).Returns(call =>
        {
            IPublishedElement element = call.Arg<IPublishedElement>();
            return new ApiElement(element.Key, element.ContentType.Alias, new Dictionary<string, object?>());
        });
        return builder;
    }

    private object? Convert((OptionalityValueConverter Converter, IPublishedPropertyType Outer) property, string stored, bool preview = false)
    {
        object? inter = property.Converter.ConvertSourceToIntermediate(_owner, property.Outer, stored, preview);
        return property.Converter.ConvertIntermediateToObject(_owner, property.Outer, PropertyCacheLevel.Element, inter, preview);
    }

    private object? ConvertForDeliveryApi((OptionalityValueConverter Converter, IPublishedPropertyType Outer) property, string stored, bool preview = false)
    {
        object? inter = property.Converter.ConvertSourceToIntermediate(_owner, property.Outer, stored, preview);
        return property.Converter.ConvertIntermediateToDeliveryApiObject(_owner, property.Outer, PropertyCacheLevel.Element, inter, preview, false);
    }

    private static string NotSet(JsonObject value) => new JsonObject { ["hasValue"] = false, ["value"] = value }.ToJsonString();

    // Block List

    [Fact]
    public void BlockList_IsABlockListModel_AndANullableApiBlockListModel()
    {
        var (converter, outer) = Create(UmbracoAliases.BlockList);

        Assert.Equal(typeof(BlockListModel), converter.GetPropertyValueType(outer));
        Assert.Equal(typeof(ApiBlockListModel), converter.GetDeliveryApiPropertyValueType(outer));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BlockList_Set_HasItsBlocksInOrder_WithTheirElementModels(bool asText)
    {
        var property = Create(UmbracoAliases.BlockList);

        var model = Assert.IsType<BlockListModel>(Convert(property, Stored(BlockListValue(), asText)));

        Assert.Empty(_log.Entries);
        Assert.Collection(
            model,
            item =>
            {
                Assert.Equal(FirstKey, item.ContentKey);
                Assert.Equal("A text block", Assert.IsType<TextBlock>(item.Content).Text);
                Assert.IsAssignableFrom<BlockListItem<TextBlock>>(item);
            },
            item =>
            {
                Assert.Equal(SecondKey, item.ContentKey);
                Assert.Equal("A quote block", Assert.IsType<QuoteBlock>(item.Content).Quote);
                Assert.IsAssignableFrom<BlockListItem<QuoteBlock>>(item);
            });
    }

    [Fact]
    public void BlockList_SetToNothing_IsTheEmptyModel()
    {
        var property = Create(UmbracoAliases.BlockList);

        Assert.Same(BlockListModel.Empty, Convert(property, SetToNothing));
        Assert.Empty(Assert.IsType<ApiBlockListModel>(ConvertForDeliveryApi(property, SetToNothing)).Items);
    }

    [Fact]
    public void BlockList_NotSet_IsNull()
    {
        var property = Create(UmbracoAliases.BlockList);

        Assert.Null(Convert(property, NotSet(BlockListValue())));
        Assert.Null(ConvertForDeliveryApi(property, NotSet(BlockListValue())));
    }

    [Fact]
    public void BlockList_InTheDeliveryApi_IsItsBlocks()
    {
        var property = Create(UmbracoAliases.BlockList);

        var model = Assert.IsType<ApiBlockListModel>(ConvertForDeliveryApi(property, Stored(BlockListValue(), false)));

        Assert.Equal(
            [(FirstKey, "textBlock"), (SecondKey, "quoteBlock")],
            model.Items.Select(i => (i.Content.Id, i.Content.ContentType)));
    }

    [Fact]
    public void BlockList_Set_HasItsSettings_WithTheirElementModel()
    {
        var property = Create(UmbracoAliases.BlockList);

        var model = Assert.IsType<BlockListModel>(Convert(property, Stored(BlockListValue(), false)));

        var item = Assert.IsAssignableFrom<BlockListItem<TextBlock, BlockSettings>>(model.First());
        Assert.Equal(SettingsKey, item.SettingsKey);
        Assert.Equal("dark", item.Settings.Theme);
        Assert.Null(model.Last().Settings);
    }

    [Fact]
    public void BlockList_InTheDeliveryApi_HasItsSettings()
    {
        var property = Create(UmbracoAliases.BlockList);

        var model = Assert.IsType<ApiBlockListModel>(ConvertForDeliveryApi(property, Stored(BlockListValue(), false)));

        Assert.Equal(SettingsKey, model.Items.First().Settings?.Id);
        Assert.Null(model.Items.Last().Settings);
    }

    [Theory]
    [InlineData(UmbracoAliases.BlockList, false)]
    [InlineData(UmbracoAliases.BlockList, true)]
    [InlineData(UmbracoAliases.BlockGrid, false)]
    [InlineData(UmbracoAliases.BlockGrid, true)]
    [InlineData(UmbracoAliases.SingleBlock, false)]
    [InlineData(UmbracoAliases.SingleBlock, true)]
    public void Blocks_AreBuiltForPreview_OnlyWhenThePropertyIs(string editorAlias, bool preview)
    {
        var property = Create(editorAlias);
        string stored = Stored(
            editorAlias switch
            {
                UmbracoAliases.BlockList => BlockListValue(),
                UmbracoAliases.BlockGrid => BlockGridValue(),
                _ => SingleBlockValue(),
            },
            false);

        Assert.NotNull(Convert(property, stored, preview));
        Assert.NotEmpty(_previews);
        Assert.All(_previews, p => Assert.Equal(preview, p));

        _previews.Clear();
        Assert.NotNull(ConvertForDeliveryApi(property, stored, preview));
        Assert.NotEmpty(_previews);
        Assert.All(_previews, p => Assert.Equal(preview, p));
    }

    // Block Grid

    [Fact]
    public void BlockGrid_IsABlockGridModel_AndANullableApiBlockGridModel()
    {
        var (converter, outer) = Create(UmbracoAliases.BlockGrid);

        Assert.Equal(typeof(BlockGridModel), converter.GetPropertyValueType(outer));
        Assert.Equal(typeof(ApiBlockGridModel), converter.GetDeliveryApiPropertyValueType(outer));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BlockGrid_Set_HasItsBlocksAndAreas_WithTheirElementModels(bool asText)
    {
        var property = Create(UmbracoAliases.BlockGrid);

        var model = Assert.IsType<BlockGridModel>(Convert(property, Stored(BlockGridValue(), asText)));

        Assert.Empty(_log.Entries);
        Assert.Equal(12, model.GridColumns);
        Assert.Collection(
            model,
            section =>
            {
                Assert.IsAssignableFrom<BlockGridItem<SectionBlock>>(section);
                Assert.Equal(12, section.AreaGridColumns);
                BlockGridArea area = Assert.Single(section.Areas);
                Assert.Equal("main", area.Alias);
                BlockGridItem inArea = Assert.Single(area);
                Assert.Equal(InAreaKey, inArea.ContentKey);
                Assert.Equal(6, inArea.ColumnSpan);
                Assert.Equal("A text block in an area", Assert.IsType<TextBlock>(inArea.Content).Text);
            },
            quote =>
            {
                Assert.Equal(SecondKey, quote.ContentKey);
                Assert.Equal("A quote block", Assert.IsType<QuoteBlock>(quote.Content).Quote);
            });
    }

    [Fact]
    public void BlockGrid_SetToNothing_IsTheEmptyModel()
    {
        var property = Create(UmbracoAliases.BlockGrid);

        Assert.Same(BlockGridModel.Empty, Convert(property, SetToNothing));
        Assert.Empty(Assert.IsType<ApiBlockGridModel>(ConvertForDeliveryApi(property, SetToNothing)).Items);
    }

    [Fact]
    public void BlockGrid_NotSet_IsNull()
    {
        var property = Create(UmbracoAliases.BlockGrid);

        Assert.Null(Convert(property, NotSet(BlockGridValue())));
        Assert.Null(ConvertForDeliveryApi(property, NotSet(BlockGridValue())));
    }

    [Fact]
    public void BlockGrid_InTheDeliveryApi_IsItsBlocksAndAreas()
    {
        var property = Create(UmbracoAliases.BlockGrid);

        var model = Assert.IsType<ApiBlockGridModel>(ConvertForDeliveryApi(property, Stored(BlockGridValue(), false)));

        Assert.Equal(12, model.GridColumns);
        Assert.Equal([SectionKey, SecondKey], model.Items.Select(i => i.Content.Id));
        ApiBlockGridArea area = Assert.Single(model.Items.First().Areas);
        Assert.Equal("main", area.Alias);
        Assert.Equal(InAreaKey, Assert.Single(area.Items).Content.Id);
    }

    // Single Block

    [Fact]
    public void SingleBlock_IsAnOptionalBlockListItem_AndAnOptionalityValueInTheDeliveryApi()
    {
        var (converter, outer) = Create(UmbracoAliases.SingleBlock);

        Assert.Equal(typeof(Optional<BlockListItem>), converter.GetPropertyValueType(outer));
        Assert.Equal(typeof(OptionalityDeliveryApiValue), converter.GetDeliveryApiPropertyValueType(outer));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SingleBlock_Set_IsTheBlock_WithItsElementModel(bool asText)
    {
        var property = Create(UmbracoAliases.SingleBlock);

        var optional = Assert.IsType<Optional<BlockListItem>>(Convert(property, Stored(SingleBlockValue(), asText)));

        Assert.Empty(_log.Entries);
        BlockListItem item = Assert.IsAssignableFrom<BlockListItem<QuoteBlock>>(optional.Value);
        Assert.Equal(SecondKey, item.ContentKey);
        Assert.Equal("A single quote block", Assert.IsType<QuoteBlock>(item.Content).Quote);
    }

    [Fact]
    public void SingleBlock_SetToNothing_IsAnOptionalWithNoValue()
    {
        var property = Create(UmbracoAliases.SingleBlock);

        var optional = Assert.IsType<Optional<BlockListItem>>(Convert(property, SetToNothing));
        Assert.Null(optional.Value);

        var api = Assert.IsType<OptionalityDeliveryApiValue>(ConvertForDeliveryApi(property, SetToNothing));
        Assert.True(api.HasValue);
        Assert.Null(api.Value);
    }

    [Fact]
    public void SingleBlock_NotSet_IsNull()
    {
        var property = Create(UmbracoAliases.SingleBlock);

        Assert.Null(Convert(property, NotSet(SingleBlockValue())));
        Assert.Null(ConvertForDeliveryApi(property, NotSet(SingleBlockValue())));
    }

    [Fact]
    public void SingleBlock_InTheDeliveryApi_IsTheBlock_InAnOptionalityValue()
    {
        var property = Create(UmbracoAliases.SingleBlock);

        var api = Assert.IsType<OptionalityDeliveryApiValue>(ConvertForDeliveryApi(property, Stored(SingleBlockValue(), false)));

        Assert.True(api.HasValue);
        Assert.Equal(SecondKey, Assert.IsType<ApiBlockItem>(api.Value).Content.Id);
    }
}
