import { html, customElement, property, state } from "@umbraco-cms/backoffice/external/lit";
import { UmbLitElement } from "@umbraco-cms/backoffice/lit-element";
import { UmbChangeEvent } from "@umbraco-cms/backoffice/event";
import { createExtensionElement } from "@umbraco-cms/backoffice/extension-api";
import { umbExtensionsRegistry } from "@umbraco-cms/backoffice/extension-registry";
import { UmbDataTypeDetailRepository } from "@umbraco-cms/backoffice/data-type";
import { UmbPropertyEditorConfigCollection } from "@umbraco-cms/backoffice/property-editor";
import type { ManifestPropertyEditorUi, UmbPropertyEditorUiElement } from "@umbraco-cms/backoffice/property-editor";

interface OptionalityValue {
  hasValue: boolean;
  value: unknown;
}

/**
 * A value saved before the property was switched to Optionality is the wrapped editor's value on its
 * own. Treat it as set (unless it's empty), so switching doesn't hide existing content.
 */
function toOptionalityValue(value: unknown): OptionalityValue | undefined {
  if (value === undefined || value === null) {
    return undefined;
  }
  if (typeof value === "object" && typeof (value as Partial<OptionalityValue>).hasValue === "boolean") {
    return value as OptionalityValue;
  }
  return { hasValue: !(typeof value === "string" && value.trim() === ""), value };
}

@customElement("optionality-property-editor")
export class OptionalityPropertyEditorElement extends UmbLitElement implements UmbPropertyEditorUiElement {
  @property({ attribute: false })
  public set value(value: OptionalityValue | unknown) {
    this.#value = toOptionalityValue(value);
    this.#syncInnerElement();
  }
  public get value(): OptionalityValue | undefined {
    return this.#value;
  }
  #value?: OptionalityValue;

  @property({ attribute: false })
  public set config(config: UmbPropertyEditorConfigCollection | undefined) {
    this.#config = config;
    this.#resolveInnerEditor();
  }
  public get config(): UmbPropertyEditorConfigCollection | undefined {
    return this.#config;
  }
  #config?: UmbPropertyEditorConfigCollection;

  @property({ type: Boolean })
  public readonly = false;

  @property({ type: Boolean })
  public mandatory = false;

  @property()
  public mandatoryMessage?: string;

  @state()
  private _innerElement?: UmbPropertyEditorUiElement;

  readonly #dataTypeRepository = new UmbDataTypeDetailRepository(this);
  #innerDataTypeKey?: string;

  async #resolveInnerEditor() {
    const key = this.#config?.getValueByAlias<string>("innerDataTypeKey");
    if (!key || key === this.#innerDataTypeKey) {
      return;
    }
    this.#innerDataTypeKey = key;

    const { data: dataType } = await this.#dataTypeRepository.requestByUnique(key);
    if (!dataType?.editorUiAlias) {
      this.#setInnerElement(undefined);
      return;
    }

    const manifest = umbExtensionsRegistry.getByAlias<ManifestPropertyEditorUi>(dataType.editorUiAlias);
    if (!manifest) {
      this.#setInnerElement(undefined);
      return;
    }

    const element = await createExtensionElement(manifest);
    if (!element) {
      this.#setInnerElement(undefined);
      return;
    }

    element.manifest = manifest;
    element.config = new UmbPropertyEditorConfigCollection(dataType.values ?? []);
    this.#setInnerElement(element);
  }

  #setInnerElement(element: UmbPropertyEditorUiElement | undefined) {
    if (this._innerElement) {
      this._innerElement.removeEventListener("change", this.#onInnerChange);
    }
    this._innerElement = element;
    if (this._innerElement) {
      this._innerElement.addEventListener("change", this.#onInnerChange);
      this.#syncInnerElement();
    }
  }

  #syncInnerElement() {
    if (!this._innerElement) {
      return;
    }
    this._innerElement.value = this.#value?.value;
    // Disabling (rather than unmounting) the inner element when unchecked preserves its internal state.
    this._innerElement.readonly = this.readonly || !this.#value?.hasValue;
    // The checkbox itself is never mandatory - unchecking is always valid, that's the point of this editor.
    // A Document Type's Mandatory setting is forwarded to the inner editor, and only while checked.
    this._innerElement.mandatory = this.mandatory && !!this.#value?.hasValue;
    this._innerElement.mandatoryMessage = this.mandatoryMessage;
  }

  #onInnerChange = (event: Event) => {
    const inner = event.target as UmbPropertyEditorUiElement;
    this.value = { hasValue: true, value: inner.value };
    this.dispatchEvent(new UmbChangeEvent());
  };

  #onHasValueChange(event: Event) {
    const hasValue = (event.target as HTMLInputElement).checked;
    // Preserve the last inner value on uncheck so re-checking restores the editor's draft.
    this.value = { hasValue, value: this.#value?.value };
    this.dispatchEvent(new UmbChangeEvent());
  }

  override render() {
    return html`
      <uui-toggle
        label="Has value"
        ?checked=${this.#value?.hasValue ?? false}
        ?disabled=${this.readonly}
        @change=${this.#onHasValueChange}
      ></uui-toggle>
      ${this._innerElement}
    `;
  }

  public destroy(): void {
    this.#setInnerElement(undefined);
  }

  override disconnectedCallback(): void {
    this.destroy();
    super.disconnectedCallback();
  }
}

export default OptionalityPropertyEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    "optionality-property-editor": OptionalityPropertyEditorElement;
  }
}
