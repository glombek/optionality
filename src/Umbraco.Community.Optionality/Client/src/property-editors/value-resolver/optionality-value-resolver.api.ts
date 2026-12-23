import type { UmbPropertyValueData, UmbPropertyValueResolver } from "@umbraco-cms/backoffice/property";
import { wrappedEditorAlias, type OptionalityValue } from "../optionality-value.js";

type PropertyValue = UmbPropertyValueData<Partial<OptionalityValue> | null | undefined> & { editorAlias?: string };

/**
 * Hands the wrapped value to Umbraco as an inner value with the wrapped editor's alias, as a block editor
 * hands over its blocks' values. Umbraco then runs the wrapped editor's own cloner and resolver on it, so
 * copying a block that holds a wrapped block editor gives the inner blocks new keys, and saving merges
 * their culture variants, as it would unwrapped.
 */
export class OptionalityValueResolver implements UmbPropertyValueResolver<PropertyValue, UmbPropertyValueData> {
  async processValues(
    property: PropertyValue,
    valuesCallback: (values: Array<UmbPropertyValueData>) => Promise<Array<UmbPropertyValueData> | undefined>,
  ) {
    const envelope = property.value;
    const editorAlias = wrappedEditorAlias(envelope?.value);
    if (!envelope || !editorAlias) {
      return property;
    }
    const inner = { ...property, editorAlias, value: envelope.value } as UmbPropertyValueData;
    const [processed] = (await valuesCallback([inner])) ?? [];
    return processed ? { ...property, value: { ...envelope, value: processed.value } } : property;
  }

  destroy() {}
}

export { OptionalityValueResolver as api };
