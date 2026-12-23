import type { ManifestPropertyEditorSchema, ManifestPropertyEditorUi } from "@umbraco-cms/backoffice/property-editor";
import type { ManifestPropertyValueResolver } from "@umbraco-cms/backoffice/property";
import type { ManifestPropertyValidationPathTranslator } from "@umbraco-cms/backoffice/validation";

export const manifests: Array<
  | ManifestPropertyEditorSchema
  | ManifestPropertyEditorUi
  | ManifestPropertyValidationPathTranslator<unknown>
  | ManifestPropertyValueResolver
> = [
  {
    type: "propertyEditorSchema",
    alias: "Umbraco.Community.Optionality",
    name: "Optionality",
    meta: {
      defaultPropertyEditorUiAlias: "Umbraco.Community.Optionality.PropertyEditorUi",
    },
  },
  {
    type: "propertyEditorUi",
    alias: "Umbraco.Community.Optionality.PropertyEditorUi",
    name: "Optionality",
    element: () => import("./property-editor/optionality-property-editor.element.js"),
    meta: {
      label: "Optionality",
      icon: "icon-checkbox",
      group: "common",
      propertyEditorSchemaAlias: "Umbraco.Community.Optionality",
      supportsReadOnly: true,
      settings: {
        properties: [
          {
            label: "Data Type",
            description: "Pick the existing Data Type to wrap and make optional.",
            alias: "innerDataTypeKey",
            propertyEditorUiAlias: "Umbraco.Community.Optionality.ConfigEditor",
          },
          {
            label: "#optionality_toggleLabelSetting",
            description: "{#optionality_toggleLabelSettingDescription}",
            alias: "toggleLabel",
            propertyEditorUiAlias: "Umb.PropertyEditorUi.TextBox",
          },
        ],
      },
    },
  },
  {
    type: "propertyEditorUi",
    alias: "Umbraco.Community.Optionality.ConfigEditor",
    name: "Optionality Data Type Picker",
    element: () => import("./config-editor/optionality-config-editor.element.js"),
    meta: {
      label: "Optionality: Data Type Picker",
      icon: "icon-autofill",
      group: "common",
    },
  },
  {
    type: "propertyValidationPathTranslator",
    alias: "Umbraco.Community.Optionality.ValidationPathTranslator",
    name: "Optionality Validation Path Translator",
    forEditorAlias: "Umbraco.Community.Optionality",
    api: () => import("./validation/optionality-validation-path-translator.api.js"),
  },
  {
    type: "propertyValueResolver",
    alias: "Umbraco.Community.Optionality.ValueResolver",
    name: "Optionality Value Resolver",
    forEditorAlias: "Umbraco.Community.Optionality",
    api: () => import("./value-resolver/optionality-value-resolver.api.js"),
  },
];
