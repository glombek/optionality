using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;

namespace Umbraco.Community.Optionality.EmptyValues;

/// <summary>The registered <see cref="IOptionalityEmptyValueProvider"/>s, in order.</summary>
public class OptionalityEmptyValueProviderCollection(Func<IEnumerable<IOptionalityEmptyValueProvider>> items)
    : BuilderCollectionBase<IOptionalityEmptyValueProvider>(items)
{
    /// <summary>Whether a provider has an empty value for <paramref name="type"/>.</summary>
    public bool HasEmptyValue(Type type) => this.Any(provider => provider.HasEmptyValue(type));

    /// <summary>The first provider's empty value for <paramref name="type"/>, or <c>null</c> if none has one.</summary>
    public object? GetEmptyValue(Type type) =>
        this.FirstOrDefault(provider => provider.HasEmptyValue(type))?.GetEmptyValue(type);
}

public class OptionalityEmptyValueProviderCollectionBuilder
    : OrderedCollectionBuilderBase<OptionalityEmptyValueProviderCollectionBuilder, OptionalityEmptyValueProviderCollection, IOptionalityEmptyValueProvider>
{
    protected override OptionalityEmptyValueProviderCollectionBuilder This => this;
}

public static class OptionalityEmptyValueProviderBuilderExtensions
{
    /// <summary>The providers of empty values for wrapped types. See <see cref="IOptionalityEmptyValueProvider"/>.</summary>
    public static OptionalityEmptyValueProviderCollectionBuilder OptionalityEmptyValueProviders(this IUmbracoBuilder builder) =>
        builder.WithCollectionBuilder<OptionalityEmptyValueProviderCollectionBuilder>();
}
