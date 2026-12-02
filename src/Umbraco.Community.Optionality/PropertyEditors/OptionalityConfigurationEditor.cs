using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.PropertyEditors;

namespace Umbraco.Community.Optionality.PropertyEditors;

public class OptionalityConfigurationEditor : ConfigurationEditor<OptionalityConfiguration>
{
    public OptionalityConfigurationEditor(IIOHelper ioHelper)
        : base(ioHelper)
    {
    }
}
