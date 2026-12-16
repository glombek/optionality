using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Community.Optionality.Composers;
using Umbraco.Community.Optionality.EmptyValues;
using Xunit;

namespace Umbraco.Community.Optionality.Tests;

public class OptionalityEmptyValueProviderTests
{
    private class SiteProvider : IOptionalityEmptyValueProvider
    {
        public bool? HasEmptyValue(IPublishedPropertyType wrapped, Type type) =>
            type == typeof(DateTime) || wrapped.EditorAlias == Umbraco.Cms.Core.Constants.PropertyEditors.Aliases.RadioButtonList ? true : null;

        public object GetEmptyValue(IPublishedPropertyType wrapped, Type type) =>
            type == typeof(DateTime) ? DateTime.UnixEpoch : "none";
    }

    private sealed class OtherSiteProvider : SiteProvider;

    private sealed class SiteBuiltInProvider : BuiltInEmptyValueProvider;

    private static void PackageComposer(IUmbracoBuilder builder) => new OptionalityComposer().Compose(builder);

    /// <summary>The providers a site has after its composers have run in this order.</summary>
    private static OptionalityEmptyValueProviderCollection Compose(params Action<IUmbracoBuilder>[] composers)
    {
        var services = new ServiceCollection();
        var providers = new OptionalityEmptyValueProviderCollectionBuilder();
        IUmbracoBuilder builder = Substitute.For<IUmbracoBuilder>();
        builder.Services.Returns(services);
        builder.WithCollectionBuilder<OptionalityEmptyValueProviderCollectionBuilder>().Returns(providers);
        builder.WithCollectionBuilder<DataEditorCollectionBuilder>().Returns(new DataEditorCollectionBuilder());
        builder.WithCollectionBuilder<PropertyValueConverterCollectionBuilder>().Returns(new PropertyValueConverterCollectionBuilder());

        foreach (Action<IUmbracoBuilder> compose in composers)
        {
            compose(builder);
        }

        providers.RegisterWith(services);
        return services.BuildServiceProvider().GetRequiredService<OptionalityEmptyValueProviderCollection>();
    }

    private static IPublishedPropertyType Wrapped(string editorAlias)
    {
        IPublishedPropertyType wrapped = Substitute.For<IPublishedPropertyType>();
        wrapped.EditorAlias.Returns(editorAlias);
        return wrapped;
    }

    private static void AssertSiteProviderWins(OptionalityEmptyValueProviderCollection providers)
    {
        IPublishedPropertyType date = Wrapped("Umbraco.DateTime");
        Assert.True(providers.HasEmptyValue(date, typeof(DateTime)));
        Assert.Equal(DateTime.UnixEpoch, providers.GetEmptyValue(date, typeof(DateTime)));

        IPublishedPropertyType radiobox = Wrapped(Umbraco.Cms.Core.Constants.PropertyEditors.Aliases.RadioButtonList);
        Assert.True(providers.HasEmptyValue(radiobox, typeof(string)));
        Assert.Equal("none", providers.GetEmptyValue(radiobox, typeof(string)));

        // Where the site's provider has no answer, the built-in one's still counts.
        Assert.False(providers.HasEmptyValue(date, typeof(DateOnly)));
    }

    [Fact]
    public void AnAppendedProvider_IsAskedBeforeTheBuiltInOne_WhicheverComposerRunsFirst()
    {
        static void SiteComposer(IUmbracoBuilder builder) => builder.OptionalityEmptyValueProviders().Append<SiteProvider>();

        AssertSiteProviderWins(Compose(SiteComposer, PackageComposer));
        AssertSiteProviderWins(Compose(PackageComposer, SiteComposer));
    }

    [Fact]
    public void InsertedProviders_KeepTheirOrder()
    {
        OptionalityEmptyValueProviderCollection providers = Compose(
            PackageComposer,
            builder => builder.OptionalityEmptyValueProviders()
                .InsertAfter<BuiltInEmptyValueProvider, SiteProvider>()
                .InsertBefore<SiteProvider, OtherSiteProvider>());

        Assert.Equal(
            [typeof(OtherSiteProvider), typeof(SiteProvider), typeof(BuiltInEmptyValueProvider)],
            providers.Select(p => p.GetType()));
    }

    [Fact]
    public void TheBuiltInProvider_CanBeRemovedOrReplaced()
    {
        Assert.Empty(Compose(PackageComposer, builder => builder.OptionalityEmptyValueProviders().Remove<BuiltInEmptyValueProvider>()));

        // A site's own version of it is a provider like any other, so it stays where it's put.
        OptionalityEmptyValueProviderCollection replaced = Compose(
            PackageComposer,
            builder => builder.OptionalityEmptyValueProviders()
                .Replace<BuiltInEmptyValueProvider, SiteBuiltInProvider>()
                .Append<SiteProvider>());
        Assert.Equal([typeof(SiteBuiltInProvider), typeof(SiteProvider)], replaced.Select(p => p.GetType()));
    }
}
