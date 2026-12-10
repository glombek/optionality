using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.Optionality.EmptyValues;
using Umbraco.Community.Optionality.PropertyEditors;

namespace Umbraco.Community.Optionality.Tests;

internal static class TestConverters
{
    /// <summary>An Optionality value converter with the built-in empty values, as the package registers it.</summary>
    public static OptionalityValueConverter Create(
        IDataTypeService dataTypeService,
        IPublishedContentTypeFactory contentTypeFactory,
        bool alwaysReturnOptional = false) =>
        new(
            dataTypeService,
            contentTypeFactory,
            NullLogger<OptionalityValueConverter>.Instance,
            new OptionalityEmptyValueProviderCollection(() => [new BuiltInEmptyValueProvider()]),
            Options.Create(new OptionalitySettings { AlwaysReturnOptional = alwaysReturnOptional }));
}
