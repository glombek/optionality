using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Models.PublishedContent;

namespace Umbraco.Community.Optionality.EmptyValues;

/// <summary>The registered <see cref="IOptionalityEmptyValueProvider"/>s, in order, with <see cref="BuiltInEmptyValueProvider"/> last.</summary>
public class OptionalityEmptyValueProviderCollection(Func<IEnumerable<IOptionalityEmptyValueProvider>> items)
    : BuilderCollectionBase<IOptionalityEmptyValueProvider>(items)
{
    /// <summary>The first provider's answer, or <c>null</c> if none has one.</summary>
    public bool? HasEmptyValue(IPublishedPropertyType wrapped, Type type) =>
        this.Select(provider => provider.HasEmptyValue(wrapped, type)).FirstOrDefault(answer => answer is not null);

    /// <summary>
    /// The empty value of the first provider with an answer, or <c>null</c> if it has none.
    /// <paramref name="decidedBy"/> is the type the answer is for, when <paramref name="type"/> is its real type.
    /// </summary>
    public object? GetEmptyValue(IPublishedPropertyType wrapped, Type type, Type? decidedBy = null) =>
        this.FirstOrDefault(provider => provider.HasEmptyValue(wrapped, decidedBy ?? type) is not null) is { } provider
        && provider.HasEmptyValue(wrapped, decidedBy ?? type) == true
            ? provider.GetEmptyValue(wrapped, type)
            : null;
}

public class OptionalityEmptyValueProviderCollectionBuilder
    : OrderedCollectionBuilderBase<OptionalityEmptyValueProviderCollectionBuilder, OptionalityEmptyValueProviderCollection, IOptionalityEmptyValueProvider>
{
    protected override OptionalityEmptyValueProviderCollectionBuilder This => this;

    // The built-in provider goes last, so a site's providers override it whichever composer runs first.
    protected override IEnumerable<Type> GetRegisteringTypes(IEnumerable<Type> types) =>
        types.OrderBy(type => type == typeof(BuiltInEmptyValueProvider));
}

public static class OptionalityEmptyValueProviderBuilderExtensions
{
    /// <summary>The providers of empty values for wrapped types. See <see cref="IOptionalityEmptyValueProvider"/>.</summary>
    public static OptionalityEmptyValueProviderCollectionBuilder OptionalityEmptyValueProviders(this IUmbracoBuilder builder) =>
        builder.WithCollectionBuilder<OptionalityEmptyValueProviderCollectionBuilder>();
}
