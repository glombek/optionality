#if UMBRACO_19_OR_GREATER
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Search.Indexing;
using Umbraco.Cms.Core.Search.Indexing.Collection;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>Umbraco 19's indexing, where each property editor has a handler rather than a factory on the editor.</summary>
public class OptionalityPropertyValueHandlerTests
{
    private const string Alias = "strapline";
    private const string InnerEditorAlias = "Test.Inner";

    private static readonly Guid InnerKey = Guid.NewGuid();
    private static readonly Guid OuterKey = Guid.NewGuid();

    /// <summary>A real one, as property types clean their alias with it and the alias is the index field.</summary>
    private static readonly IShortStringHelper ShortStringHelper =
        new DefaultShortStringHelper(new DefaultShortStringHelperConfig().WithDefault(new RequestHandlerSettings()));

    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();
    private readonly IDataType _outerDataType = Substitute.For<IDataType>();
    private readonly IContentBase _content = Substitute.For<IContentBase>();
    private readonly RecordingHandler _innerHandler = new(InnerEditorAlias);
    private readonly List<IPropertyValueHandler> _handlers = [];
    private readonly OptionalityPropertyValueHandler _handler;

    public OptionalityPropertyValueHandlerTests()
    {
        _outerDataType.HasIdentity.Returns(true);
        _outerDataType.Key.Returns(OuterKey);
        _outerDataType.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        _outerDataType.DatabaseType.Returns(ValueStorageType.Ntext);
        _outerDataType.ConfigurationObject.Returns(new OptionalityConfiguration { InnerDataTypeKey = InnerKey });
        _dataTypeService.GetAsync(OuterKey).Returns(_outerDataType);
        SetUpInner(Substitute.For<IDataEditor>());

        IServiceProvider services = new ServiceCollection()
            .AddSingleton(new PropertyValueHandlerCollection(() => _handlers))
            .BuildServiceProvider();
        _handler = new OptionalityPropertyValueHandler(_dataTypeService, ShortStringHelper, services);
        _handlers.AddRange([_handler, _innerHandler]);
    }

    private void SetUpInner(IDataEditor editor, ValueStorageType storageType = ValueStorageType.Nvarchar)
    {
        IDataType inner = Substitute.For<IDataType>();
        inner.HasIdentity.Returns(true);
        inner.Key.Returns(InnerKey);
        inner.Editor.Returns(editor);
        inner.EditorAlias.Returns(InnerEditorAlias);
        inner.DatabaseType.Returns(storageType);
        _dataTypeService.GetAsync(InnerKey).Returns(inner);
    }

    private PropertyType OuterPropertyType(ContentVariation variations = ContentVariation.Nothing, bool supportsPublishing = true) =>
        new(ShortStringHelper, _outerDataType, Alias) { Variations = variations, SupportsPublishing = supportsPublishing };

    private Property PropertyWith(object? stored)
    {
        var property = new Property(OuterPropertyType());
        property.SetValue(stored);
        property.PublishValues();
        return property;
    }

    private static string Envelope(string value, bool hasValue = true) =>
        $$"""{"hasValue":{{(hasValue ? "true" : "false")}},"value":{{value}},"dataType":"{{InnerKey}}"}""";

    private IndexField[] Index(IProperty property, string? culture = null, string? segment = null, bool published = true) =>
        _handler.GetIndexFields(property, culture, segment, published, _content).ToArray();

    private static void AssertIndexed(object? expected, IndexField[] indexed, string? culture = null, string? segment = null)
    {
        IndexField field = Assert.Single(indexed);
        Assert.Equal(Alias, field.FieldName);
        Assert.Equal(culture, field.Culture);
        Assert.Equal(segment, field.Segment);
        Assert.Equal(expected?.ToString(), Assert.Single(field.Value.Texts!));
    }

    [Fact]
    public void HandlesOnlyOptionalityProperties()
    {
        Assert.True(_handler.CanHandle(OuterPropertyType()));
        Assert.False(_handler.CanHandle(new PropertyType(ShortStringHelper, InnerEditorAlias, ValueStorageType.Nvarchar, Alias)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NotSet_IndexesNothing(bool published)
    {
        Assert.Empty(Index(PropertyWith(Envelope("\"Hidden draft\"", hasValue: false)), published: published));
        Assert.Empty(_innerHandler.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void NothingStored_IndexesNothing(string? stored) => Assert.Empty(Index(PropertyWith(stored)));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Set_IndexesOnlyTheInnerValue(bool published) =>
        AssertIndexed("Fresh fish", Index(PropertyWith(Envelope("\"Fresh fish\"")), published: published));

    [Fact]
    public void Set_GivesTheWrappedHandlerTheWrappedDataTypesStorageType()
    {
        SetUpInner(Substitute.For<IDataEditor>(), ValueStorageType.Decimal);

        Index(PropertyWith(Envelope("5")));

        Assert.Equal(5m, Assert.Single(_innerHandler.Calls).Value);
    }

    [Fact]
    public void PassesTheWrappedHandlerTheIndexingContext()
    {
        Index(PropertyWith(Envelope("\"Fresh fish\"")), published: false);

        RecordingHandler.Call call = Assert.Single(_innerHandler.Calls);
        Assert.Equal(InnerKey, call.Property.PropertyType.DataTypeKey);
        Assert.Equal(InnerEditorAlias, call.Property.PropertyType.PropertyEditorAlias);
        Assert.Equal(Alias, call.Property.Alias);
        Assert.False(call.Published);
        Assert.Same(_content, call.Content);
    }

    [Fact]
    public void PrefersACustomHandlerForTheWrappedEditor()
    {
        var custom = new RecordingHandler(InnerEditorAlias, "custom");
        _handlers.Insert(0, new CoreRecordingHandler(InnerEditorAlias, "core"));
        _handlers.Add(custom);
        _handlers.Remove(_innerHandler);

        Assert.Equal("custom", Assert.Single(Assert.Single(Index(PropertyWith(Envelope("\"Fresh fish\"")))).Value.Keywords!));
    }

    [Fact]
    public void NoHandlerForTheWrappedEditor_IndexesNothing()
    {
        _handlers.Remove(_innerHandler);

        Assert.Empty(Index(PropertyWith(Envelope("\"Fresh fish\""))));
    }

    [Fact]
    public void IndexesThePublishedOrDraftValueAsAsked()
    {
        Property property = PropertyWith(Envelope("\"Published\""));
        property.SetValue(Envelope("\"Draft\""));

        AssertIndexed("Published", Index(property, published: true));
        AssertIndexed("Draft", Index(property, published: false));
    }

    [Fact]
    public void TurnedOffInTheDraft_StillIndexesThePublishedValue()
    {
        Property property = PropertyWith(Envelope("\"Published\""));
        property.SetValue(Envelope("\"Published\"", hasValue: false));

        AssertIndexed("Published", Index(property, published: true));
        Assert.Empty(Index(property, published: false));
    }

    [Fact]
    public void NeverPublished_IndexesNothingAsPublished()
    {
        var property = new Property(OuterPropertyType());
        property.SetValue(Envelope("\"Draft\""));

        Assert.Empty(Index(property, published: true));
    }

    /// <summary>Media and members have no published values, so Umbraco reads the current one either way.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithoutPublishingSupport_IndexesTheCurrentValue(bool published)
    {
        var property = new Property(OuterPropertyType(supportsPublishing: false));
        property.SetValue(Envelope("\"Fresh fish\""));

        AssertIndexed("Fresh fish", Index(property, published: published));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IndexesEachCultureAndSegmentsOwnValue(bool published)
    {
        var property = new Property(OuterPropertyType(ContentVariation.CultureAndSegment));
        property.SetValue(Envelope("\"Fish\""), "en-US");
        property.SetValue(Envelope("\"Fish for members\""), "en-US", "members");
        property.SetValue(Envelope("\"Skjult\"", hasValue: false), "da-DK");
        property.PublishValues();

        AssertIndexed("Fish", Index(property, "en-US", published: published), "en-US");
        AssertIndexed("Fish for members", Index(property, "en-US", "members", published), "en-US", "members");
        Assert.Empty(Index(property, "da-DK", published: published));
    }

    [Theory]
    [InlineData(ValueStorageType.Integer)]
    [InlineData(ValueStorageType.Decimal)]
    [InlineData(ValueStorageType.Date)]
    public void ValueThatDoesntFitTheWrappedDataType_IndexesNothing(ValueStorageType storageType)
    {
        SetUpInner(Substitute.For<IDataEditor>(), storageType);

        Assert.Empty(Index(PropertyWith(Envelope("\"Fresh fish\""))));
    }

    [Fact]
    public void ValueSavedBeforeOptionality_IsIndexedAsItIs() =>
        AssertIndexed("Fresh fish", Index(PropertyWith("Fresh fish")));

    [Fact]
    public void DeletedWrappedDataType_IndexesNothing()
    {
        _dataTypeService.GetAsync(InnerKey).Returns((IDataType?)null);

        Assert.Empty(Index(PropertyWith(Envelope("\"Fresh fish\""))));
    }

    [Fact]
    public void NoWrappedDataTypePicked_IndexesNothing()
    {
        _outerDataType.ConfigurationObject.Returns(new OptionalityConfiguration());

        Assert.Empty(Index(PropertyWith(Envelope("\"Fresh fish\""))));
    }

    /// <summary>As unwrapped, where Umbraco finds no handler for an editor that isn't installed.</summary>
    [Fact]
    public void WrappedEditorNotInstalled_IndexesNothing()
    {
        SetUpInner(new MissingPropertyEditor(InnerEditorAlias, Substitute.For<IDataValueEditorFactory>()));

        Assert.Empty(Index(PropertyWith(Envelope("\"Fresh fish\""))));
        Assert.Empty(_innerHandler.Calls);
    }

    /// <summary>Indexes a property's value as text, and records what it was given.</summary>
    private class RecordingHandler(string editorAlias, string? keyword = null) : IPropertyValueHandler
    {
        public record Call(IProperty Property, object? Value, bool Published, IContentBase Content);

        public List<Call> Calls { get; } = [];

        public bool CanHandle(IPropertyType propertyType) => propertyType.PropertyEditorAlias == editorAlias;

        public IEnumerable<IndexField> GetIndexFields(IProperty property, string? culture, string? segment, bool published, IContentBase contentContext)
        {
            object? value = property.GetValue(culture, segment, published);
            Calls.Add(new Call(property, value, published, contentContext));
            if (value is null)
            {
                return [];
            }

            IndexValue indexValue = keyword is null ? new IndexValue { Texts = [value.ToString()!] } : new IndexValue { Keywords = [keyword] };
            return [new IndexField(property.Alias, indexValue, culture, segment)];
        }
    }

    private sealed class CoreRecordingHandler(string editorAlias, string keyword)
        : RecordingHandler(editorAlias, keyword), ICorePropertyValueHandler;
}
#endif
