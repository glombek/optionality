using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Umbraco.Cms.Core.Cache.PropertyEditors;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Blocks;
using Umbraco.Cms.Core.Models.Validation;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Infrastructure.Serialization;
using Umbraco.Community.Optionality.PropertyEditors;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>
/// The JSON paths of a wrapped block editor's validation errors, as Umbraco reports them to the backoffice.
/// The backoffice's validation path translator for Optionality relies on them being the wrapped editor's
/// own paths under the envelope's <c>value</c>: a property's <c>$.value.contentData[1].values[1].value</c>
/// becomes <c>$.value.value.contentData[1].values[1].value</c>.
/// </summary>
public class OptionalityBlockValidationPathTests
{
    private static readonly Guid InnerKey = Guid.NewGuid();
    private static readonly Guid QuoteKey = Guid.NewGuid();
    private static readonly IJsonSerializer JsonSerializer = new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory());

    private readonly IShortStringHelper _shortStringHelper = Substitute.For<IShortStringHelper>();

    /// <summary>A Block List's value editor with Umbraco's own block validator, which rejects an author of "ada".</summary>
    private DataValueEditor CreateBlockListEditor()
    {
        IPropertyType author = Substitute.For<IPropertyType>();
        author.Alias.Returns("author");
        IContentType quote = Substitute.For<IContentType>();
        quote.Key.Returns(QuoteKey);
        quote.Alias.Returns("quote");
        quote.CompositionPropertyTypes.Returns([author]);
        quote.PropertyTypes.Returns([author]);

        IBlockEditorElementTypeCache elementTypes = Substitute.For<IBlockEditorElementTypeCache>();
        elementTypes.GetMany(Arg.Any<IEnumerable<Guid>>()).Returns([quote]);
        elementTypes.GetAll().Returns([quote]);

        IPropertyValidationService validation = Substitute.For<IPropertyValidationService>();
        validation
            .ValidatePropertyValue(Arg.Any<IPropertyType>(), Arg.Any<object?>(), Arg.Any<PropertyValidationContext>())
            .Returns(call => Equals(call.ArgAt<object?>(1)?.ToString(), "ada")
                ? [new ValidationResult("Start the author's name with a capital letter.", ["value"])]
                : []);

        var editor = new DataValueEditor(_shortStringHelper, JsonSerializer, Substitute.For<IIOHelper>(), new DataEditorAttribute(Umbraco.Cms.Core.Constants.PropertyEditors.Aliases.BlockList) { ValueType = ValueTypes.Json });
        var values = new BlockEditorValues<BlockListValue, BlockListLayoutItem>(new BlockListEditorDataConverter(JsonSerializer), elementTypes, NullLogger.Instance);
        editor.Validators.Add(new BlockEditorValidator<BlockListValue, BlockListLayoutItem>(validation, values, elementTypes));
        return editor;
    }

    private OptionalityDataValueEditor CreateOptionalityEditor(IDataValueEditor inner)
    {
        IDataEditor innerDataEditor = Substitute.For<IDataEditor>();
        innerDataEditor.GetValueEditor(Arg.Any<object?>()).Returns(inner);
        IDataType innerDataType = Substitute.For<IDataType>();
        innerDataType.Key.Returns(InnerKey);
        innerDataType.Editor.Returns(innerDataEditor);
        innerDataType.EditorAlias.Returns(Umbraco.Cms.Core.Constants.PropertyEditors.Aliases.BlockList);
        IDataTypeService dataTypes = Substitute.For<IDataTypeService>();
        dataTypes.GetAsync(InnerKey).Returns(innerDataType);

        return new OptionalityDataValueEditor(
            _shortStringHelper,
            JsonSerializer,
            Substitute.For<IIOHelper>(),
            new DataEditorAttribute(Constants.PropertyEditors.OptionalityAlias) { ValueType = ValueTypes.Json },
            dataTypes)
        {
            ConfigurationObject = new OptionalityConfiguration { InnerDataTypeKey = InnerKey },
        };
    }

    /// <summary>A Block List value as the backoffice sends it: two quote blocks, the second with a bad author.</summary>
    private static JsonObject BlockList()
    {
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        JsonObject Block(Guid key, string author) => new()
        {
            ["key"] = key,
            ["contentTypeKey"] = QuoteKey,
            ["values"] = new JsonArray(new JsonObject { ["alias"] = "author", ["value"] = author, ["culture"] = null, ["segment"] = null }),
        };
        return new JsonObject
        {
            ["layout"] = new JsonObject { ["Umbraco.BlockList"] = new JsonArray(new JsonObject { ["contentKey"] = first }, new JsonObject { ["contentKey"] = second }) },
            ["contentData"] = new JsonArray(Block(first, "Grace"), Block(second, "ada")),
            ["settingsData"] = new JsonArray(),
            ["expose"] = new JsonArray(new JsonObject { ["contentKey"] = first }, new JsonObject { ["contentKey"] = second }),
        };
    }

    /// <summary>The JSON paths Umbraco reports for validation results, after the property's <c>value</c>.</summary>
    private static string[] JsonPaths(IEnumerable<ValidationResult> results)
    {
        // Umbraco's own conversion of nested validation results to JSON paths, which the Management API uses.
        Type validator = typeof(IDataValueEditor).Assembly.GetType("Umbraco.Cms.Core.PropertyEditors.Validation.JsonPathValidator", throwOnError: true)!;
        MethodInfo extract = validator.GetMethod("ExtractJsonPathValidationErrors", BindingFlags.Public | BindingFlags.Static)!;
        return results
            .SelectMany(result => ((IEnumerable<object>)extract.Invoke(null, [result])!)
                .Select(error => (string)error.GetType().GetProperty("JsonPath")!.GetValue(error)!))
            .ToArray();
    }

    [Fact]
    public void AWrappedBlockListsErrors_AreItsOwnPaths_UnderTheEnvelopesValue()
    {
        DataValueEditor blockList = CreateBlockListEditor();
        string[] unwrapped = JsonPaths(blockList.Validate(BlockList(), false, null, PropertyValidationContext.Empty()));

        OptionalityDataValueEditor optionality = CreateOptionalityEditor(blockList);
        var envelope = new JsonObject { ["hasValue"] = true, ["value"] = BlockList() };
        string[] wrapped = JsonPaths(optionality.Validate(envelope, false, null, PropertyValidationContext.Empty()));

        // The Management API puts these after the property's own path, e.g. $.values[4].value, and the
        // backoffice reads them relative to the property: $.value.contentData[1]… and $.value.value.contentData[1]….
        Assert.Equal([".contentData[1].values[0].value"], unwrapped);
        Assert.Equal([".value.contentData[1].values[0].value"], wrapped);
    }

    [Fact]
    public void AnUnsetWrappedBlockList_HasNoErrors()
    {
        OptionalityDataValueEditor optionality = CreateOptionalityEditor(CreateBlockListEditor());
        var envelope = new JsonObject { ["hasValue"] = false, ["value"] = BlockList() };

        Assert.Empty(optionality.Validate(envelope, false, null, PropertyValidationContext.Empty()));
    }
}
