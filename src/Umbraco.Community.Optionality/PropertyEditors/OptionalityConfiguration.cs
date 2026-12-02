using Umbraco.Cms.Core.PropertyEditors;

namespace Umbraco.Community.Optionality.PropertyEditors;

public class OptionalityConfiguration
{
    [ConfigurationField("innerDataTypeKey")]
    public Guid? InnerDataTypeKey { get; set; }
}
