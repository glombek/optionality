using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Extensions;

namespace Umbraco.Community.Optionality.PropertyEditors;

/// <summary>
/// Keeps Optionality in step with Data Type changes, so changing which Data Type is wrapped (or the
/// wrapped Data Type itself) takes effect without a restart.
/// </summary>
public class OptionalityDataTypeChanges(
    IDataTypeService dataTypeService,
    DistributedCache distributedCache)
    : INotificationAsyncHandler<DataTypeSavedNotification>,
        INotificationAsyncHandler<DataTypeDeletedNotification>
{
    /// <summary>
    /// When a wrapped Data Type changes, Umbraco only rebuilds the published types that use it
    /// directly. Optionality properties use the Optionality Data Type, so refresh those too, or their
    /// <c>Optional&lt;T&gt;</c> type would stay as it was until a restart. Rebuilding them is also what
    /// makes <see cref="OptionalityValueConverter"/> resolve the wrapped Data Type again, as it caches
    /// per published property type.
    /// </summary>
    public Task HandleAsync(DataTypeSavedNotification notification, CancellationToken cancellationToken) =>
        RefreshWrappersAsync(notification.SavedEntities);

    public Task HandleAsync(DataTypeDeletedNotification notification, CancellationToken cancellationToken) =>
        RefreshWrappersAsync(notification.DeletedEntities);

    private async Task RefreshWrappersAsync(IEnumerable<IDataType> changed)
    {
        HashSet<Guid> changedKeys = changed
            .Where(d => d.EditorAlias != Constants.PropertyEditors.OptionalityAlias)
            .Select(d => d.Key)
            .ToHashSet();
        if (changedKeys.Count == 0)
        {
            return;
        }

        IDataType[] wrappers = (await dataTypeService.GetByEditorAliasAsync(Constants.PropertyEditors.OptionalityAlias))
            .Where(d => d.ConfigurationObject is OptionalityConfiguration { InnerDataTypeKey: Guid key } && changedKeys.Contains(key))
            .ToArray();
        if (wrappers.Length > 0)
        {
            distributedCache.RefreshDataTypeCache(wrappers);
        }
    }
}
