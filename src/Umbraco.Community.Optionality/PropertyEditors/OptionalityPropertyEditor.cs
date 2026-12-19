using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;

namespace Umbraco.Community.Optionality.PropertyEditors;

[DataEditor(Constants.PropertyEditors.OptionalityAlias, ValueType = ValueTypes.Json)]
public class OptionalityPropertyEditor : DataEditor
{
    private readonly IIOHelper _ioHelper;

    public OptionalityPropertyEditor(
        IDataValueEditorFactory dataValueEditorFactory,
        IIOHelper ioHelper,
        IDataTypeService dataTypeService,
        IShortStringHelper shortStringHelper)
        : base(dataValueEditorFactory)
    {
        _ioHelper = ioHelper;
#if !UMBRACO_19_OR_GREATER
        PropertyIndexValueFactory = new OptionalityPropertyIndexValueFactory(dataTypeService, shortStringHelper);
#endif
    }

#if !UMBRACO_19_OR_GREATER
    public override IPropertyIndexValueFactory PropertyIndexValueFactory { get; }
#endif

    protected override IConfigurationEditor CreateConfigurationEditor() => new OptionalityConfigurationEditor(_ioHelper);

    protected override IDataValueEditor CreateValueEditor() =>
        DataValueEditorFactory.Create<OptionalityDataValueEditor>(Attribute!);
}
