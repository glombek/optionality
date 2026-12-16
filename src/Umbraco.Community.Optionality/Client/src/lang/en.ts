import type { UmbLocalizationDictionary } from "@umbraco-cms/backoffice/localization-api";

export default {
  optionality: {
    hasValue: "Has value",
    notSet: "Not set",
    blocksUnsupported: "Optionality doesn't support block editors yet. Editors may not be able to add blocks.",
    toggleLabelSetting: "Toggle label",
    toggleLabelSettingDescription: 'The text next to the toggle, e.g. "Override" or "Set a value". Leave empty for "Has value".',
  },
} satisfies UmbLocalizationDictionary;
