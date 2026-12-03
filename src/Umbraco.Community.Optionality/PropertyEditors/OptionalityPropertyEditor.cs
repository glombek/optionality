using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;

namespace Umbraco.Community.Optionality.PropertyEditors;

[DataEditor(Constants.PropertyEditors.OptionalityAlias, ValueType = ValueTypes.Json)]
public class OptionalityPropertyEditor : DataEditor
{
    private readonly IIOHelper _ioHelper;

    public OptionalityPropertyEditor(IDataValueEditorFactory dataValueEditorFactory, IIOHelper ioHelper)
        : base(dataValueEditorFactory)
    {
        _ioHelper = ioHelper;
    }

    protected override IConfigurationEditor CreateConfigurationEditor() => new OptionalityConfigurationEditor(_ioHelper);

    protected override IDataValueEditor CreateValueEditor() =>
        DataValueEditorFactory.Create<OptionalityDataValueEditor>(Attribute!);
}
