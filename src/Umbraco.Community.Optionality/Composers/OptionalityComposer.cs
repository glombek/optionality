using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Community.Optionality.PropertyEditors;

namespace Umbraco.Community.Optionality.Composers;

public class OptionalityComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.DataEditors().Add<OptionalityPropertyEditor>();
        builder.PropertyValueConverters().Append<OptionalityValueConverter>();
        builder.AddNotificationAsyncHandler<DataTypeSavingNotification, OptionalityDataTypeGuard>();

        builder
            .AddNotificationAsyncHandler<DataTypeSavedNotification, OptionalityDataTypeChanges>()
            .AddNotificationAsyncHandler<DataTypeDeletedNotification, OptionalityDataTypeChanges>();
    }
}
