using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using UmbracoAliases = Umbraco.Cms.Core.Constants.PropertyEditors.Aliases;

namespace Umbraco.Community.Optionality.PropertyEditors;

/// <summary>
/// Stops an Optionality Data Type being saved wrapping something it can't sensibly wrap, however it's
/// saved (backoffice, Management API, uSync): another Optionality Data Type (including itself, which
/// would loop forever), or an editor with no value to make optional.
/// </summary>
public class OptionalityDataTypeGuard(IDataTypeService dataTypeService) : INotificationAsyncHandler<DataTypeSavingNotification>
{
    /// <summary>Editors that don't hold a value an editor sets, so wrapping them makes no sense.</summary>
    public static readonly IReadOnlySet<string> UnwrappableEditors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Constants.PropertyEditors.OptionalityAlias,
        UmbracoAliases.Label,
    };

    public async Task HandleAsync(DataTypeSavingNotification notification, CancellationToken cancellationToken)
    {
        foreach (IDataType dataType in notification.SavedEntities.Where(d => d.EditorAlias == Constants.PropertyEditors.OptionalityAlias))
        {
            if (await GetProblemAsync(dataType) is { } problem)
            {
                notification.CancelOperation(new EventMessage("Optionality", problem, EventMessageType.Error));
                return;
            }
        }
    }

    /// <summary>Why this Optionality Data Type's wrapped Data Type isn't allowed, or null if it's fine.</summary>
    public async Task<string?> GetProblemAsync(IDataType dataType)
    {
        if (dataType.ConfigurationObject is not OptionalityConfiguration { InnerDataTypeKey: Guid innerKey })
        {
            // Nothing picked yet is allowed, so a Data Type can be created and configured in steps.
            return null;
        }

        if (innerKey == dataType.Key)
        {
            return $"\"{dataType.Name}\" can't wrap itself. Pick the Data Type it should make optional.";
        }

        IDataType? inner = await dataTypeService.GetAsync(innerKey);
        if (inner is null)
        {
            return $"\"{dataType.Name}\" wraps a Data Type that doesn't exist. Pick another one.";
        }

        if (UnwrappableEditors.Contains(inner.EditorAlias))
        {
            return inner.EditorAlias == Constants.PropertyEditors.OptionalityAlias
                ? $"\"{dataType.Name}\" can't wrap \"{inner.Name}\", which is already an Optionality Data Type. Wrap the Data Type that one wraps instead."
                : $"\"{dataType.Name}\" can't wrap \"{inner.Name}\": a {inner.EditorAlias} has no value to make optional.";
        }

        return null;
    }
}
