import { css, html, customElement, nothing, property, state } from "@umbraco-cms/backoffice/external/lit";
import { UmbLitElement } from "@umbraco-cms/backoffice/lit-element";
import { UmbChangeEvent } from "@umbraco-cms/backoffice/event";
import { umbExtensionsRegistry } from "@umbraco-cms/backoffice/extension-registry";
import { UMB_DATA_TYPE_WORKSPACE_CONTEXT, UmbDataTypeDetailRepository } from "@umbraco-cms/backoffice/data-type";
import type {
  ManifestPropertyEditorUi,
  UmbPropertyEditorConfigCollection,
  UmbPropertyEditorUiElement,
} from "@umbraco-cms/backoffice/property-editor";
import "@umbraco-cms/backoffice/data-type";

const OPTIONALITY_ALIAS = "Umbraco.Community.Optionality";

/** Editors that can't be wrapped. The server refuses them too (OptionalityDataTypeGuard). */
const UNWRAPPABLE: Record<string, string> = {
  [OPTIONALITY_ALIAS]: "is already an Optionality Data Type. Pick the Data Type that one wraps instead.",
  "Umbraco.Label": "is a Label, which has no value to make optional.",
};

/** Editors that can be wrapped, but don't work properly yet: https://github.com/glombek/optionality/issues/39 */
const UNSUPPORTED = new Set(["Umbraco.BlockList", "Umbraco.BlockGrid", "Umbraco.SingleBlock"]);

@customElement("optionality-config-editor")
export class OptionalityConfigEditorElement extends UmbLitElement implements UmbPropertyEditorUiElement {
  @property()
  public set value(value: string | undefined) {
    this.#value = value;
    this.#describe(value);
  }
  public get value(): string | undefined {
    return this.#value;
  }
  #value?: string;

  @property({ attribute: false })
  public config?: UmbPropertyEditorConfigCollection;

  @property({ type: Boolean, reflect: true })
  public readonly = false;

  /** "Textstring (Text Box)": the wrapped Data Type and its editor. */
  @state()
  private _wrapped?: string;

  @state()
  private _problem?: string;

  @state()
  private _unsupported = false;

  readonly #dataTypeRepository = new UmbDataTypeDetailRepository(this);

  /** The Data Type being edited, so picking it can be refused as wrapping itself. */
  #ownUnique?: string | null;

  constructor() {
    super();
    this.consumeContext(UMB_DATA_TYPE_WORKSPACE_CONTEXT, (context) => {
      this.#ownUnique = context?.getUnique();
    });
  }

  async #load(unique: string) {
    const { data } = await this.#dataTypeRepository.requestByUnique(unique);
    return data;
  }

  async #describe(unique: string | undefined) {
    this._problem = undefined;
    this._unsupported = false;
    if (!unique) {
      this._wrapped = undefined;
      return;
    }
    const dataType = await this.#load(unique);
    if (unique !== this.#value) {
      // The value changed while this one loaded, so a later call describes it.
      return;
    }
    if (!dataType) {
      this._wrapped = undefined;
      this._problem = "The wrapped Data Type no longer exists. Pick another one.";
      return;
    }
    const editorUi = dataType.editorUiAlias
      ? umbExtensionsRegistry.getByAlias<ManifestPropertyEditorUi>(dataType.editorUiAlias)
      : undefined;
    const editorName = editorUi?.meta?.label ?? editorUi?.name ?? dataType.editorAlias;
    this._wrapped = editorName ? `${dataType.name} (${editorName})` : dataType.name;
    this._unsupported = !!dataType.editorAlias && UNSUPPORTED.has(dataType.editorAlias);
  }

  override render() {
    return html`
      <umb-data-type-input
        min="1"
        max="1"
        .selection=${this.#value ? [this.#value] : []}
        ?readonly=${this.readonly}
        @change=${this.#onChange}
      ></umb-data-type-input>
      ${this._problem ? html`<p class="problem">${this._problem}</p>` : nothing}
      ${this._wrapped && !this._problem ? html`<p class="wrapped">Wraps ${this._wrapped}</p>` : nothing}
      ${this._unsupported && !this._problem
        ? html`<p class="warning">${this.localize.term("optionality_blocksUnsupported")}</p>`
        : nothing}
    `;
  }

  async #onChange(event: Event) {
    const target = event.target as HTMLElement & { selection: Array<string> };
    const [selected] = target.selection ?? [];
    this._problem = undefined;

    if (selected && selected === this.#ownUnique) {
      this._problem = "A Data Type can't wrap itself. Pick the Data Type it should make optional.";
      target.selection = this.#value ? [this.#value] : [];
      return;
    }

    if (selected) {
      const dataType = await this.#load(selected);
      const reason = dataType?.editorAlias ? UNWRAPPABLE[dataType.editorAlias] : undefined;
      if (dataType && reason) {
        // Keep the previous choice rather than saving one that can't work.
        this._problem = `"${dataType.name}" ${reason}`;
        target.selection = this.#value ? [this.#value] : [];
        return;
      }
    }

    this.value = selected;
    this.dispatchEvent(new UmbChangeEvent());
  }

  static override styles = css`
    p {
      margin: var(--uui-size-space-2) 0 0;
    }
    .problem {
      color: var(--uui-color-danger);
    }
    .warning {
      color: var(--uui-color-warning-standalone);
    }
    .wrapped {
      color: var(--uui-color-text-alt);
    }
  `;
}

export default OptionalityConfigEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    "optionality-config-editor": OptionalityConfigEditorElement;
  }
}
