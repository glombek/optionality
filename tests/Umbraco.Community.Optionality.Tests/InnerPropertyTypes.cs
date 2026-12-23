using NSubstitute;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;

namespace Umbraco.Community.Optionality.Tests;

/// <summary>
/// Makes <c>contentTypeFactory.CreatePropertyType</c> return Umbraco's real published property type
/// for the wrapped Data Type, so Umbraco itself picks the wrapped converter from <c>converters</c>,
/// as it does at runtime.
/// </summary>
internal static class InnerPropertyTypes
{
    public const string InnerEditorAlias = "Test.Inner";

    public static void Setup(IPublishedContentTypeFactory contentTypeFactory, int innerDataTypeId, params IPropertyValueConverter[] converters) =>
        Setup(contentTypeFactory, innerDataTypeId, [], converters);

    /// <param name="modelTypes">The compiled models, by content type alias. As in Umbraco, any other model's <c>ClrType</c> throws.</param>
    public static void Setup(
        IPublishedContentTypeFactory contentTypeFactory,
        int innerDataTypeId,
        Dictionary<string, Type> modelTypes,
        params IPropertyValueConverter[] converters) =>
        Setup(contentTypeFactory, innerDataTypeId, InnerEditorAlias, null, modelTypes, converters);

    /// <summary>For a wrapped Data Type of a real editor, such as a Multi URL Picker, with its configuration.</summary>
    public static void Setup(
        IPublishedContentTypeFactory contentTypeFactory,
        int innerDataTypeId,
        string editorAlias,
        object? configuration,
        Dictionary<string, Type> modelTypes,
        params IPropertyValueConverter[] converters)
    {
        contentTypeFactory.GetDataType(innerDataTypeId).Returns(
            new PublishedDataType(innerDataTypeId, editorAlias, editorAlias, new Lazy<object?>(() => configuration)));

        var collection = new PropertyValueConverterCollection(() => converters);
        IPublishedModelFactory modelFactory = Substitute.For<IPublishedModelFactory>();
        modelFactory.MapModelType(Arg.Any<Type>()).Returns(call => ModelType.Map(call.Arg<Type>(), modelTypes));

        contentTypeFactory
            .CreatePropertyType(Arg.Any<IPublishedContentType>(), Arg.Any<string>(), innerDataTypeId, Arg.Any<ContentVariation>())
            .Returns(call => new PublishedPropertyType(
                call.ArgAt<IPublishedContentType>(0),
                call.ArgAt<string>(1),
                innerDataTypeId,
                true,
                call.ArgAt<ContentVariation>(3),
                collection,
                modelFactory,
                contentTypeFactory));
    }
}
