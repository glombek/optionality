import { UmbControllerHostElementMixin } from "@umbraco-cms/backoffice/controller-api";

/** A controller host for tests, as controllers (e.g. Umbraco's clone controller) need one. */
export class OptionalityTestHostElement extends UmbControllerHostElementMixin(HTMLElement) {}

if (!customElements.get("optionality-test-host")) {
  customElements.define("optionality-test-host", OptionalityTestHostElement);
}

export function createTestHost() {
  const host = document.createElement("optionality-test-host") as OptionalityTestHostElement;
  document.body.appendChild(host);
  return host;
}

declare global {
  interface HTMLElementTagNameMap {
    "optionality-test-host": OptionalityTestHostElement;
  }
}
