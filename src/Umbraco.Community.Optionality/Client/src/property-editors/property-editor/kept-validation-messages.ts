/**
 * Keeps the wrapped editor's validation messages while "Has value" is off, so they can be shown again
 * when it's turned back on. Turning it off stops reporting to the outer validation context, which
 * clears them, and a field (e.g. in an inline block) doesn't report itself invalid again until it changes.
 */
export class KeptValidationMessages<Message> {
  #reporting = false;
  #kept?: Array<Message>;

  /**
   * Call before reporting starts or stops. `current` gives the messages to keep when it stops. Returns the
   * kept messages to add back when it starts again.
   */
  sync(reporting: boolean, current: () => Array<Message>): Array<Message> | undefined {
    let restore: Array<Message> | undefined;
    if (!reporting && this.#reporting) {
      this.#kept = current();
    } else if (reporting && !this.#reporting && this.#kept?.length) {
      restore = this.#kept;
    }
    if (reporting) {
      this.#kept = undefined;
    }
    this.#reporting = reporting;
    return restore;
  }

  /** Forgets the kept messages, e.g. when the value or the wrapped editor changes, so they no longer apply. */
  clear() {
    this.#kept = undefined;
  }
}
