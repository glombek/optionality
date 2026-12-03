import { css, html, customElement, nothing, property, state } from "@umbraco-cms/backoffice/external/lit";
import { UmbLitElement } from "@umbraco-cms/backoffice/lit-element";
import { UmbChangeEvent } from "@umbraco-cms/backoffice/event";
import { createExtensionElement } from "@umbraco-cms/backoffice/extension-api";
import { umbExtensionsRegistry } from "@umbraco-cms/backoffice/extension-registry";
import { UmbDataTypeDetailRepository } from "@umbraco-cms/backoffice/data-type";
import { UMB_PROPERTY_CONTEXT } from "@umbraco-cms/backoffice/property";
import { UmbPropertyEditorConfigCollection } from "@umbraco-cms/backoffice/property-editor";
import type { ManifestPropertyEditorUi, UmbPropertyEditorUiElement } from "@umbraco-cms/backoffice/property-editor";

interface OptionalityValue {
  hasValue: boolean;
  value: unknown;
}

@customElement("optionality-property-editor")
export class OptionalityPropertyEditorElement extends UmbLitElement implements UmbPropertyEditorUiElement {
  @property({ attribute: false })
  public set value(value: OptionalityValue | undefined) {
    this.#value = value;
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

  /** The property's own label, so the toggle can be named after it for screen readers. */
  @state()
  private _propertyLabel?: string;

  constructor() {
    super();
    this.consumeContext(UMB_PROPERTY_CONTEXT, (context) => {
      this.observe(context?.label, (label) => (this._propertyLabel = label));
    });
  }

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

  async #onHasValueChange(event: Event) {
    const hasValue = (event.target as HTMLInputElement).checked;
    // Preserve the last inner value on uncheck so re-checking restores the editor's draft.
    this.value = { hasValue, value: this.#value?.value };
    this.dispatchEvent(new UmbChangeEvent());

    if (hasValue) {
      // Take the user straight to the editor they've just enabled.
      await this.updateComplete;
      (this._innerElement as HTMLElement | undefined)?.focus();
    }
  }

  override render() {
    const hasValue = this.#value?.hasValue ?? false;
    const label = this.#config?.getValueByAlias<string>("toggleLabel")?.trim() || this.localize.term("optionality_hasValue");
    return html`
      <div class="toggle">
        <uui-toggle
          label=${label}
          aria-label=${this._propertyLabel ? `${this._propertyLabel}: ${label}` : label}
          ?checked=${hasValue}
          ?disabled=${this.readonly}
          @change=${this.#onHasValueChange}
        ></uui-toggle>
        ${hasValue || !this._innerElement ? nothing : html`<span class="hint">${this.localize.term("optionality_notSet")}</span>`}
      </div>
      <div class=${hasValue ? "inner" : "inner unset"}>${this._innerElement}</div>
    `;
  }

  static override styles = css`
    .toggle {
      display: flex;
      align-items: center;
      gap: var(--uui-size-space-3);
    }
    .hint {
      color: var(--uui-color-text-alt);
      font-size: var(--uui-type-small-size);
    }
    .inner:not(:empty) {
      margin-top: var(--uui-size-space-2);
    }
    /* Faded rather than hidden when not set, so the kept value is still visible. */
    .inner.unset {
      opacity: 0.6;
    }
  `;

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
