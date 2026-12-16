import { UmbDeepState } from "@umbraco-cms/backoffice/observable-api";
import { UmbPropertyContext } from "@umbraco-cms/backoffice/property";
import type { UmbControllerHost } from "@umbraco-cms/backoffice/controller-api";

const READ_ONLY_STATE = "OPTIONALITY_INNER";

/**
 * The property as the wrapped editor sees it: the outer property, with the envelope's `value` as its value.
 * Some editors (e.g. Block List) set their value on the nearest property context instead of firing a change event.
 */
export class OptionalityInnerPropertyContext extends UmbPropertyContext<unknown> {
  readonly #innerValue = new UmbDeepState<unknown>(undefined);
  override readonly value = this.#innerValue.asObservable();

  readonly #onSetValue: (value: unknown) => void;

  constructor(host: UmbControllerHost, onSetValue: (value: unknown) => void) {
    super(host);
    this.#onSetValue = onSetValue;
  }

  /** Follows the outer property. The variant isn't here as the base class finds it from the alias. */
  inheritFrom(outer: UmbPropertyContext | undefined) {
    this.observe(outer?.alias, (alias) => this.setAlias(alias), "inheritAlias");
    this.observe(outer?.label, (label) => this.setLabel(label), "inheritLabel");
    this.observe(outer?.description, (description) => this.setDescription(description), "inheritDescription");
    this.observe(outer?.appearance, (appearance) => this.setAppearance(appearance), "inheritAppearance");
    this.observe(outer?.validation, (validation) => this.setValidation(validation), "inheritValidation");
    this.observe(outer?.dataPath, (path) => this.setDataPath(path ? `${path}.value` : undefined), "inheritDataPath");
  }

  /** Updates the value without reporting it as a change. */
  syncValue(value: unknown) {
    this.#innerValue.setValue(value);
  }

  setReadOnly(readOnly: boolean) {
    if (!readOnly) {
      this.readOnlyState.removeState(READ_ONLY_STATE);
    } else if (!this.readOnlyState.getStates().some((state) => state.unique === READ_ONLY_STATE)) {
      this.readOnlyState.addState({ unique: READ_ONLY_STATE }); // Throws if it's already there.
    }
  }

  override setValue(value: unknown) {
    this.#onSetValue(value);
  }

  override getValue(): unknown {
    return this.#innerValue.getValue();
  }

  override destroy() {
    super.destroy();
    this.#innerValue.destroy();
  }
}
