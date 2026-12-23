using Microsoft.Extensions.Options;
using NSubstitute;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Infrastructure.Serialization;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

public class OptionalityPropertyIndexValueFactoryTests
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
    private readonly IDataEditor _innerEditor = Substitute.For<IDataEditor>();

    public OptionalityPropertyIndexValueFactoryTests()
    {
        _outerDataType.HasIdentity.Returns(true);
        _outerDataType.Key.Returns(OuterKey);
        _outerDataType.EditorAlias.Returns(Constants.PropertyEditors.OptionalityAlias);
        _outerDataType.DatabaseType.Returns(ValueStorageType.Ntext);
        _outerDataType.ConfigurationObject.Returns(new OptionalityConfiguration { InnerDataTypeKey = InnerKey });
        _dataTypeService.GetAsync(OuterKey).Returns(_outerDataType);

        _innerEditor.PropertyIndexValueFactory.Returns(new DefaultPropertyIndexValueFactory());
        SetUpInner(_innerEditor);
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

    private IndexValue[] Index(IProperty property, string? culture = null, string? segment = null, bool published = true) =>
        new OptionalityPropertyIndexValueFactory(_dataTypeService, ShortStringHelper)
            .GetIndexValues(property, culture, segment, published, ["en-US", "da-DK"], new Dictionary<Guid, IContentType>())
            .ToArray();

    private static void AssertIndexed(object? expected, IndexValue[] indexed, string? culture = null)
    {
        IndexValue value = Assert.Single(indexed);
        Assert.Equal(Alias, value.FieldName);
        Assert.Equal(culture, value.Culture);
        Assert.Equal(expected, Assert.Single(value.Values));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NotSet_IndexesNothing(bool published) =>
        Assert.Empty(Index(PropertyWith(Envelope("\"Hidden draft\"", hasValue: false)), published: published));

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
    public void Set_IndexesTextThatLooksLikeADateAsItIs() =>
        AssertIndexed("2026-01-02T03:04:05", Index(PropertyWith(Envelope("\"2026-01-02T03:04:05\""))));

    [Fact]
    public void Set_GivesTheWrappedFactoryJsonValuesAsText() =>
        AssertIndexed("""[{"url":"/fish"}]""", Index(PropertyWith(Envelope("""[{"url":"/fish"}]"""))));

    [Fact]
    public void Set_GivesTheWrappedFactoryTheWrappedDataTypesStorageType()
    {
        SetUpInner(_innerEditor, ValueStorageType.Decimal);

        AssertIndexed(5m, Index(PropertyWith(Envelope("5"))));
    }

    [Fact]
    public void Set_IndexesWhatTheWrappedEditorsOwnFactoryGives()
    {
        IOptionsMonitor<IndexingSettings> settings = Substitute.For<IOptionsMonitor<IndexingSettings>>();
        settings.CurrentValue.Returns(new IndexingSettings());
        var tagFactory = new TagPropertyIndexValueFactory(new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory()), settings);
        _innerEditor.PropertyIndexValueFactory.Returns(tagFactory);

        IndexValue value = Assert.Single(Index(PropertyWith(Envelope("""["cod","crab"]"""))));

        Assert.Equal(Alias, value.FieldName);
        Assert.Equal(["cod", "crab"], value.Values);
    }

    [Fact]
    public void PassesTheWrappedFactoryTheIndexingContext()
    {
        IPropertyIndexValueFactory innerFactory = Substitute.For<IPropertyIndexValueFactory>();
        _innerEditor.PropertyIndexValueFactory.Returns(innerFactory);
        string[] cultures = ["en-US"];
        var contentTypes = new Dictionary<Guid, IContentType>();

        new OptionalityPropertyIndexValueFactory(_dataTypeService, ShortStringHelper)
            .GetIndexValues(PropertyWith(Envelope("\"Fresh fish\"")), null, null, true, cultures, contentTypes);

        innerFactory.Received(1).GetIndexValues(
            Arg.Is<IProperty>(p => p.PropertyType.DataTypeKey == InnerKey && p.PropertyType.PropertyEditorAlias == InnerEditorAlias),
            null,
            null,
            true,
            cultures,
            contentTypes);
    }

    [Fact]
    public void PassesTheWrappedFactoryTheCultureAndSegment()
    {
        IPropertyIndexValueFactory innerFactory = Substitute.For<IPropertyIndexValueFactory>();
        _innerEditor.PropertyIndexValueFactory.Returns(innerFactory);
        var property = new Property(OuterPropertyType(ContentVariation.CultureAndSegment));
        property.SetValue(Envelope("\"Fish\""), "en-US");
        property.SetValue(Envelope("\"Fish for members\""), "en-US", "members");
        property.PublishValues();
        string[] cultures = ["en-US"];
        var contentTypes = new Dictionary<Guid, IContentType>();

        new OptionalityPropertyIndexValueFactory(_dataTypeService, ShortStringHelper)
            .GetIndexValues(property, "en-US", "members", true, cultures, contentTypes);

        innerFactory.Received(1).GetIndexValues(
            Arg.Is<IProperty>(p => p.PropertyType.Variations == ContentVariation.CultureAndSegment
                && Equals(p.GetValue("en-US", "members", true), "Fish for members")),
            "en-US",
            "members",
            true,
            cultures,
            contentTypes);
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
        AssertIndexed("Fish for members", Index(property, "en-US", "members", published), "en-US");
        Assert.Empty(Index(property, "da-DK", published: published));
    }

    [Theory]
    [InlineData(ValueStorageType.Integer)]
    [InlineData(ValueStorageType.Decimal)]
    [InlineData(ValueStorageType.Date)]
    public void ValueThatDoesntFitTheWrappedDataType_IndexesNothing(ValueStorageType storageType)
    {
        SetUpInner(_innerEditor, storageType);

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

    /// <summary>As unwrapped, where Umbraco finds no editor to index the property with.</summary>
    [Fact]
    public void WrappedEditorNotInstalled_IndexesNothing()
    {
        SetUpInner(new MissingPropertyEditor(InnerEditorAlias, Substitute.For<IDataValueEditorFactory>()));

        Assert.Empty(Index(PropertyWith(Envelope("\"Fresh fish\""))));
    }

    [Fact]
    public void TheEditorUsesIt()
    {
        var editor = new OptionalityPropertyEditor(
            Substitute.For<IDataValueEditorFactory>(), Substitute.For<IIOHelper>(), _dataTypeService, ShortStringHelper);

        Assert.IsType<OptionalityPropertyIndexValueFactory>(editor.PropertyIndexValueFactory);
    }
}
