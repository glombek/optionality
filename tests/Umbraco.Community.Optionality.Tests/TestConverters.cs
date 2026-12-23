using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.Optionality.EmptyValues;
using Umbraco.Community.Optionality.PropertyEditors;

namespace Umbraco.Community.Optionality.Tests;

internal static class TestConverters
{
    /// <summary>An Optionality value converter with the built-in empty value overrides, as the package registers it, and any others.</summary>
    public static OptionalityValueConverter Create(
        IDataTypeService dataTypeService,
        IPublishedContentTypeFactory contentTypeFactory,
        bool alwaysReturnOptional = false,
        params IOptionalityEmptyValueProvider[] providers) =>
        Create(dataTypeService, contentTypeFactory, NullLogger<OptionalityValueConverter>.Instance, alwaysReturnOptional, providers);

    /// <summary>As above, logging to <paramref name="logger"/>.</summary>
    public static OptionalityValueConverter Create(
        IDataTypeService dataTypeService,
        IPublishedContentTypeFactory contentTypeFactory,
        ILogger<OptionalityValueConverter> logger,
        bool alwaysReturnOptional = false,
        params IOptionalityEmptyValueProvider[] providers) =>
        new(
            dataTypeService,
            contentTypeFactory,
            logger,
            new EditorEmptyValues(
                new OptionalityEmptyValueProviderCollection(() => [.. providers, new BuiltInEmptyValueProvider()]),
                NullLogger<EditorEmptyValues>.Instance),
            Options.Create(new OptionalitySettings { AlwaysReturnOptional = alwaysReturnOptional }));
}
