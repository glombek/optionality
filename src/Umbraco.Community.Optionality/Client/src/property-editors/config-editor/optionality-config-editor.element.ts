import { html, customElement, property } from "@umbraco-cms/backoffice/external/lit";
import { UmbLitElement } from "@umbraco-cms/backoffice/lit-element";
import { UmbChangeEvent } from "@umbraco-cms/backoffice/event";
import type { UmbPropertyEditorConfigCollection, UmbPropertyEditorUiElement } from "@umbraco-cms/backoffice/property-editor";
import "@umbraco-cms/backoffice/data-type";

@customElement("optionality-config-editor")
export class OptionalityConfigEditorElement extends UmbLitElement implements UmbPropertyEditorUiElement {
  @property()
  public value?: string;

  @property({ attribute: false })
  public config?: UmbPropertyEditorConfigCollection;

  @property({ type: Boolean, reflect: true })
  public readonly = false;

  override render() {
    return html`
      <umb-data-type-input
        min="1"
        max="1"
        .selection=${this.value ? [this.value] : []}
        ?readonly=${this.readonly}
        @change=${this.#onChange}
      ></umb-data-type-input>
    `;
  }

  #onChange(event: Event) {
    const target = event.target as HTMLElement & { selection: Array<string> };
    const [selected] = target.selection ?? [];
    this.value = selected;
    this.dispatchEvent(new UmbChangeEvent());
  }
}

export default OptionalityConfigEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    "optionality-config-editor": OptionalityConfigEditorElement;
  }
}
