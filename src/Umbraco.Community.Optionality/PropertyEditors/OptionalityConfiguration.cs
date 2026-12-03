using Umbraco.Cms.Core.PropertyEditors;

namespace Umbraco.Community.Optionality.PropertyEditors;

public class OptionalityConfiguration
{
    [ConfigurationField("innerDataTypeKey")]
    public Guid? InnerDataTypeKey { get; set; }

    /// <summary>The backoffice toggle's text, e.g. "Override"; "Has value" when empty.</summary>
    [ConfigurationField("toggleLabel")]
    public string? ToggleLabel { get; set; }
}
