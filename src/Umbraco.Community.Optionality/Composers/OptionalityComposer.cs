using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Community.Optionality.EmptyValues;
using Umbraco.Community.Optionality.PropertyEditors;

namespace Umbraco.Community.Optionality.Composers;

public class OptionalityComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.DataEditors().Add<OptionalityPropertyEditor>();
        builder.PropertyValueConverters().Append<OptionalityValueConverter>();
        builder.OptionalityEmptyValueProviders().Append<BuiltInEmptyValueProvider>();
        builder.Services.AddSingleton<EditorEmptyValues>();
        builder.Services.AddOptions<OptionalitySettings>().BindConfiguration(OptionalitySettings.SectionName);
        builder.AddNotificationAsyncHandler<DataTypeSavingNotification, OptionalityDataTypeGuard>();

        builder
            .AddNotificationAsyncHandler<DataTypeSavedNotification, OptionalityDataTypeChanges>()
            .AddNotificationAsyncHandler<DataTypeDeletedNotification, OptionalityDataTypeChanges>();
    }
}
