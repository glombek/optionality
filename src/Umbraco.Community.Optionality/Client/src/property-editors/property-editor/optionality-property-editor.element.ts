import { css, html, customElement, nothing, property, state } from "@umbraco-cms/backoffice/external/lit";
import { UmbLitElement } from "@umbraco-cms/backoffice/lit-element";
import { UmbChangeEvent } from "@umbraco-cms/backoffice/event";
import { createExtensionElement, UmbExtensionsApiInitializer } from "@umbraco-cms/backoffice/extension-api";
import { umbExtensionsRegistry } from "@umbraco-cms/backoffice/extension-registry";
import { UmbDataTypeDetailRepository } from "@umbraco-cms/backoffice/data-type";
import { UMB_PROPERTY_CONTEXT } from "@umbraco-cms/backoffice/property";
import { UmbPropertyEditorConfigCollection } from "@umbraco-cms/backoffice/property-editor";
import { UmbApiError } from "@umbraco-cms/backoffice/resources";
import {
  UMB_VALIDATION_CONTEXT,
  UmbFormControlMixin,
  UmbValidationContext,
  UmbValidationInvalidEvent,
  UmbValidationValidEvent,
} from "@umbraco-cms/backoffice/validation";
import type { ManifestPropertyContext } from "@umbraco-cms/backoffice/property";
import type { ManifestPropertyEditorUi, UmbPropertyEditorUiElement } from "@umbraco-cms/backoffice/property-editor";
import { OptionalityInnerPropertyContext } from "./optionality-inner-property.context.js";
import { KeptValidationMessages } from "./kept-validation-messages.js";
import type { OptionalityValue } from "../optionality-value.js";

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

type FormControl = Parameters<OptionalityPropertyEditorElement["addFormControlElement"]>[0];

function isFormControl(element: object | undefined): element is FormControl {
  return !!element && "checkValidity" in element && "validity" in element;
}

@customElement("optionality-property-editor")
export class OptionalityPropertyEditorElement
  extends UmbFormControlMixin<OptionalityValue | undefined, typeof UmbLitElement, undefined>(UmbLitElement)
  implements UmbPropertyEditorUiElement
{
  @property({ attribute: false })
  public override set value(value: OptionalityValue | unknown) {
    const incoming = toOptionalityValue(value);
    if (JSON.stringify(incoming) !== JSON.stringify(this.#value)) {
      // Set from outside (e.g. the page reloaded after saving), so kept messages no longer apply.
      this.#keptMessages.clear();
    }
    this.#setValue(incoming);
  }
  public override get value(): OptionalityValue | undefined {
    return this.#value;
  }
  #value?: OptionalityValue;

  /** Sets the value from this editor, e.g. its toggle or the wrapped editor, which keeps kept messages. */
  #setValue(value: OptionalityValue | undefined) {
    this.#value = value;
    this.#syncInnerElement();
  }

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

  /** Why there's no wrapped editor to show, e.g. its Data Type has been deleted. */
  @state()
  private _problem?: string;

  /** The wrapped editor's UI, for its property actions (e.g. a Block List's copy, paste and sort). */
  @state()
  private _innerEditorUiAlias?: string;

  /** The property's own label, so the toggle can be named after it for screen readers. */
  @state()
  private _propertyLabel?: string;

  readonly #innerContext = new OptionalityInnerPropertyContext(this, (value) => this.#onInnerContextValue(value));

  /** Holds the validation of anything inside the wrapped editor (e.g. blocks), and reports it only while set. */
  readonly #innerValidation = new UmbValidationContext(this);
  #outerValidation?: typeof UMB_VALIDATION_CONTEXT.TYPE;
  readonly #keptMessages = new KeptValidationMessages<
    ReturnType<UmbValidationContext["messages"]["getNotFilteredMessages"]>[number]
  >();
  #dataPath?: string;
  #formControl?: FormControl;

  constructor() {
    super();
    this.#innerValidation.autoReport();
    this.consumeContext(UMB_VALIDATION_CONTEXT, (context) => {
      this.#outerValidation = context;
      this.#syncInnerValidation();
    }).skipHost();
    // Skips this element, which provides the wrapped editor's property context.
    this.consumeContext(UMB_PROPERTY_CONTEXT, (context) => {
      this.#innerContext.inheritFrom(context);
      this.observe(context?.dataPath, (dataPath) => {
        this.#dataPath = dataPath;
        this.#syncInnerValidation();
      });
      this.observe(context?.label, (label) => {
        this._propertyLabel = label;
        if (this._innerElement) {
          this._innerElement.name = label;
        }
      });
    }).skipHost();
  }

  /**
   * The property contexts Umbraco gives the wrapped editor's UI when it isn't wrapped, such as a block
   * editor's clipboard and sort mode, which its block picker and property actions need.
   */
  #innerPropertyContexts?: UmbExtensionsApiInitializer<ManifestPropertyContext, "propertyContext">;

  readonly #dataTypeRepository = new UmbDataTypeDetailRepository(this);
  #innerDataTypeKey?: string;

  async #resolveInnerEditor() {
    const key = this.#config?.getValueByAlias<string>("innerDataTypeKey");
    if (!key) {
      this.#innerDataTypeKey = undefined;
      this.#setProblem("No Data Type has been chosen to wrap. Pick one in this property's Data Type settings.");
      return;
    }
    if (key === this.#innerDataTypeKey) {
      return;
    }
    this.#innerDataTypeKey = key;

    const { data: dataType, error } = await this.#dataTypeRepository.requestByUnique(key);
    if (key !== this.#innerDataTypeKey) {
      return; // Destroyed, or given another Data Type to wrap, while loading.
    }
    if (!dataType) {
      const notFound = !error || (UmbApiError.isUmbApiError(error) && error.status === 404);
      if (!notFound) {
        // Forget the key, so the next config update tries loading it again.
        this.#innerDataTypeKey = undefined;
      }
      this.#setProblem(
        notFound
          ? "The Data Type this property wraps no longer exists. Pick another one in this property's Data Type settings. The saved value is kept."
          : "The Data Type this property wraps couldn't be loaded. Try reloading the page. The saved value is kept.",
      );
      return;
    }

    const manifest = dataType.editorUiAlias
      ? umbExtensionsRegistry.getByAlias<ManifestPropertyEditorUi>(dataType.editorUiAlias)
      : undefined;
    const element = manifest ? await createExtensionElement(manifest) : undefined;
    if (key !== this.#innerDataTypeKey) {
      element?.destroy?.();
      return;
    }
    if (!manifest || !element) {
      this.#setProblem(`The editor for the wrapped Data Type "${dataType.name}" isn't available.`);
      return;
    }

    this._problem = undefined;

    element.manifest = manifest;
    element.name = this._propertyLabel;
    element.dataSourceAlias = dataType.editorDataSourceAlias ?? undefined;
    this.#innerContext.setEditorManifest(manifest);
    this.#innerContext.setEditorDataSourceAlias(element.dataSourceAlias);
    this.#innerContext.setConfig(dataType.values);
    this.#setInnerElement(element);
    this.#createInnerPropertyContexts(manifest.alias);
    // After the value, as Umbraco does: a Dropdown only lists a saved option its Data Type no longer has
    // if it has the value when it gets its config.
    element.config = new UmbPropertyEditorConfigCollection(dataType.values ?? []);
  }

  /** As `umb-property` does for its editor. They're provided here, where the wrapped editor finds its property context. */
  #createInnerPropertyContexts(editorUiAlias: string) {
    this.#innerPropertyContexts = new UmbExtensionsApiInitializer<ManifestPropertyContext, "propertyContext">(
      this,
      umbExtensionsRegistry,
      "propertyContext",
      [],
      (manifest) => manifest.forPropertyEditorUis.includes(editorUiAlias),
    );
    this._innerEditorUiAlias = editorUiAlias;
  }

  #setProblem(problem: string) {
    this._problem = problem;
    this.#setInnerElement(undefined);
  }

  #setInnerElement(element: UmbPropertyEditorUiElement | undefined) {
    if (this._innerElement) {
      this._innerElement.removeEventListener("change", this.#onInnerChange);
      this._innerElement.removeEventListener(UmbValidationInvalidEvent.TYPE, this.#onInnerValidityChange);
      this._innerElement.removeEventListener(UmbValidationValidEvent.TYPE, this.#onInnerValidityChange);
      this._innerElement.destroy?.();
    }
    this.#innerPropertyContexts?.destroy();
    this.#innerPropertyContexts = undefined;
    // Messages kept for the previous wrapped editor don't apply to another one.
    this.#keptMessages.clear();
    this._innerEditorUiAlias = undefined;
    this._innerElement = element;
    this.#innerContext.setEditor(element);
    if (this._innerElement) {
      this._innerElement.addEventListener("change", this.#onInnerChange);
      this._innerElement.addEventListener(UmbValidationInvalidEvent.TYPE, this.#onInnerValidityChange);
      this._innerElement.addEventListener(UmbValidationValidEvent.TYPE, this.#onInnerValidityChange);
      this.#syncInnerElement();
    }
  }

  #syncInnerElement() {
    // The API sends `null` for nothing, which a Numeric would count as below its minimum.
    const innerValue = this.#value?.value ?? undefined;
    this.#innerContext.syncValue(innerValue);
    if (this._innerElement) {
      this._innerElement.value = innerValue;
    }
    this.#syncInnerState();
    this.#syncInnerValidation();
  }

  #syncInnerValidation() {
    if (!this.#dataPath) {
      return;
    }
    const outer = this.#value?.hasValue ? this.#outerValidation : undefined;
    const restore = this.#keptMessages.sync(!!outer, () => this.#innerValidation.messages.getNotFilteredMessages());
    this.#innerValidation.inheritFrom(outer, `${this.#dataPath}.value`);
    if (restore) {
      this.#innerValidation.messages.addMessageObjects(restore);
    }
  }

  #syncInnerState() {
    // Disabling (rather than unmounting) the inner element when unchecked preserves its internal state.
    const readOnly = this.readonly || !this.#value?.hasValue;
    this.#innerContext.setReadOnly(readOnly);
    if (!this._innerElement) {
      return;
    }
    this._innerElement.readonly = readOnly;
    // The checkbox itself is never mandatory - unchecking is always valid, that's the point of this editor.
    // A Document Type's Mandatory setting is forwarded to the inner editor, and only while checked.
    this._innerElement.mandatory = this.mandatory && !!this.#value?.hasValue;
    if (this.mandatoryMessage) {
      // Otherwise the wrapped editor keeps its own default message, as it can't be invalid without one.
      this._innerElement.mandatoryMessage = this.mandatoryMessage;
    }
    // Umbraco's block editors don't update themselves when `readonly` changes.
    (this._innerElement as Partial<UmbLitElement>).requestUpdate?.();
  }

  #onInnerChange = (event: Event) => {
    const inner = event.target as UmbPropertyEditorUiElement;
    this.#setValue({ hasValue: true, value: inner.value });
    this.dispatchEvent(new UmbChangeEvent());
  };

  // UmbFormControlMixin doesn't re-run its validators when a form control's validity changes.
  #onInnerValidityChange = () => {
    if (this.#formControl) {
      this._runValidators();
    }
  };

  #onInnerContextValue(value: unknown) {
    // An editor can do this while loading, to tidy up its value, so it mustn't turn "Has value" on.
    this.#setValue({ hasValue: this.#value?.hasValue ?? false, value });
    this.dispatchEvent(new UmbChangeEvent());
  }

  async #onHasValueChange(event: Event) {
    const hasValue = (event.target as HTMLInputElement).checked;
    // Preserve the last inner value on uncheck so re-checking restores the editor's draft.
    this.#setValue({ hasValue, value: this.#value?.value });
    this.dispatchEvent(new UmbChangeEvent());

    if (hasValue) {
      // Take the user straight to the editor they've just enabled.
      await this.updateComplete;
      (this._innerElement as HTMLElement | undefined)?.focus();
    }
  }

  override willUpdate(changedProperties: Map<PropertyKey, unknown>) {
    super.willUpdate(changedProperties);
    if (["readonly", "mandatory", "mandatoryMessage"].some((name) => changedProperties.has(name))) {
      this.#syncInnerState();
    }
  }

  override updated(changedProperties: Map<PropertyKey, unknown>) {
    // Once rendered, as a form control has to be inside this element to be reported as invalid.
    const control = this.#value?.hasValue && isFormControl(this._innerElement) ? this._innerElement : undefined;
    if (control !== this.#formControl) {
      if (this.#formControl) {
        this.removeFormControlElement(this.#formControl);
      }
      this.#formControl = control;
      if (control) {
        this.addFormControlElement(control);
      }
    }
    super.updated(changedProperties);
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
        ${hasValue && this._innerEditorUiAlias
          ? html`<umb-property-action-menu
              id="action-menu"
              .propertyEditorUiAlias=${this._innerEditorUiAlias}
            ></umb-property-action-menu>`
          : nothing}
      </div>
      ${this._problem ? html`<p class="problem">${this._problem}</p>` : nothing}
      <div class=${hasValue ? "inner" : "inner unset"}>${this._innerElement}</div>
    `;
  }

  static override styles = css`
    .problem {
      color: var(--uui-color-danger);
      margin: var(--uui-size-space-2) 0 0;
    }
    .toggle {
      display: flex;
      align-items: center;
      gap: var(--uui-size-space-3);
      /* Above the wrapped editor, which can reach up into this row: an empty Multi URL Picker's list
         has a negative top margin, and would otherwise catch clicks meant for the toggle. */
      position: relative;
      z-index: 1;
    }
    /* The wrapped editor's property actions, shown on hover as umb-property shows its own. */
    #action-menu {
      margin-left: auto;
      opacity: 0;
      transition: opacity 90ms;
    }
    :host(:hover) #action-menu,
    :host(:focus-within) #action-menu {
      opacity: 1;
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

  override destroy(): void {
    this.#innerDataTypeKey = undefined;
    this.#setInnerElement(undefined);
    super.destroy();
  }
}

export default OptionalityPropertyEditorElement;

declare global {
  interface HTMLElementTagNameMap {
    "optionality-property-editor": OptionalityPropertyEditorElement;
  }
}
