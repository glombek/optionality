using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using UmbracoAliases = Umbraco.Cms.Core.Constants.PropertyEditors.Aliases;

namespace Umbraco.Community.Optionality.PropertyEditors;

/// <summary>
/// Stops an Optionality Data Type being saved wrapping something it can't sensibly wrap, however it's
/// saved (backoffice, Management API, uSync): another Optionality Data Type (including itself, which
/// would loop forever), or an editor with no value to make optional. It also stops a Data Type that's
/// wrapped by an Optionality Data Type being switched to one of those editors.
/// </summary>
public class OptionalityDataTypeGuard(IDataTypeService dataTypeService, ILogger<OptionalityDataTypeGuard> logger)
    : INotificationAsyncHandler<DataTypeSavingNotification>
{
    /// <summary>Editors that don't hold a value an editor sets, so wrapping them makes no sense.</summary>
    public static readonly IReadOnlySet<string> UnwrappableEditors = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Constants.PropertyEditors.OptionalityAlias,
        UmbracoAliases.Label,
    };

    public async Task HandleAsync(DataTypeSavingNotification notification, CancellationToken cancellationToken)
    {
        foreach (IDataType dataType in notification.SavedEntities)
        {
            string? problem = dataType.EditorAlias == Constants.PropertyEditors.OptionalityAlias
                ? await GetProblemAsync(dataType)
                : null;
            problem ??= await GetWrappedProblemAsync(dataType);

            if (problem is not null)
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
            // Allowed, so imports (uSync, Deploy, packages) can save this before the Data Type it wraps,
            // and it can still be saved (renamed, say) after the wrapped one is deleted. The backoffice
            // says the wrapped Data Type no longer exists, and the property shows no editor until it's fixed.
            logger.LogWarning(
                "Optionality Data Type {DataTypeName} ({DataTypeKey}) wraps Data Type {InnerDataTypeKey}, which doesn't exist.",
                dataType.Name,
                dataType.Key,
                innerKey);
            return null;
        }

        if (UnwrappableEditors.Contains(inner.EditorAlias))
        {
            return inner.EditorAlias == Constants.PropertyEditors.OptionalityAlias
                ? $"\"{dataType.Name}\" can't wrap \"{inner.Name}\", which is already an Optionality Data Type. Wrap the Data Type that one wraps instead."
                : $"\"{dataType.Name}\" can't wrap \"{inner.Name}\": {DescribeEditor(inner.EditorAlias)} has no value to make optional.";
        }

        return null;
    }

    /// <summary>
    /// Why this Data Type can't use its editor because an Optionality Data Type wraps it (it's being
    /// switched to an editor that can't be wrapped), or null if it's fine.
    /// </summary>
    public async Task<string?> GetWrappedProblemAsync(IDataType dataType)
    {
        if (!UnwrappableEditors.Contains(dataType.EditorAlias) || !dataType.HasIdentity)
        {
            // A new Data Type can't be wrapped by anything yet.
            return null;
        }

        IEnumerable<IDataType> optionalityDataTypes = await dataTypeService.GetByEditorAliasAsync(Constants.PropertyEditors.OptionalityAlias);
        IDataType? wrapper = optionalityDataTypes.FirstOrDefault(d =>
            d.Key != dataType.Key
            && d.ConfigurationObject is OptionalityConfiguration { InnerDataTypeKey: Guid innerKey }
            && innerKey == dataType.Key);

        if (wrapper is null)
        {
            return null;
        }

        return dataType.EditorAlias == Constants.PropertyEditors.OptionalityAlias
            ? $"\"{dataType.Name}\" can't be an Optionality Data Type, as the Optionality Data Type \"{wrapper.Name}\" wraps it. Change what \"{wrapper.Name}\" wraps first."
            : $"\"{dataType.Name}\" can't be {DescribeEditor(dataType.EditorAlias)}, as the Optionality Data Type \"{wrapper.Name}\" wraps it and {DescribeEditor(dataType.EditorAlias)} has no value to make optional. Change what \"{wrapper.Name}\" wraps first.";
    }

    private static string DescribeEditor(string editorAlias) => editorAlias switch
    {
        UmbracoAliases.Label => "a Label",
        Constants.PropertyEditors.OptionalityAlias => "an Optionality Data Type",
        _ => $"a {editorAlias}",
    };
}
