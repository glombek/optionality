import { describe, expect, test } from "vitest";
import { KeptValidationMessages } from "./kept-validation-messages.js";

describe("KeptValidationMessages", () => {
  test("gives back the messages it had when reporting stopped, when it starts again", () => {
    const kept = new KeptValidationMessages<string>();
    expect(kept.sync(true, () => [])).toBeUndefined();
    // "Has value" turned off: keeps the messages there were.
    expect(kept.sync(false, () => ["error"])).toBeUndefined();
    // And on again: they're to be added back.
    expect(kept.sync(true, () => [])).toEqual(["error"]);
  });

  test("gives them back only once", () => {
    const kept = new KeptValidationMessages<string>();
    kept.sync(true, () => []);
    kept.sync(false, () => ["error"]);
    kept.sync(true, () => []);
    expect(kept.sync(true, () => [])).toBeUndefined();
    kept.sync(false, () => []);
    expect(kept.sync(true, () => [])).toBeUndefined();
  });

  test("keeps nothing if it never reported", () => {
    const kept = new KeptValidationMessages<string>();
    const current = () => {
      throw new Error("Shouldn't be asked for messages");
    };
    expect(kept.sync(false, current)).toBeUndefined();
    expect(kept.sync(true, () => [])).toBeUndefined();
  });

  test("gives nothing back when there were no messages", () => {
    const kept = new KeptValidationMessages<string>();
    kept.sync(true, () => []);
    kept.sync(false, () => []);
    expect(kept.sync(true, () => [])).toBeUndefined();
  });

  test("gives nothing back after it's cleared, e.g. as the value changed from outside", () => {
    const kept = new KeptValidationMessages<string>();
    kept.sync(true, () => []);
    kept.sync(false, () => ["stale error"]);
    kept.clear();
    expect(kept.sync(true, () => [])).toBeUndefined();
  });

  test("staying off doesn't replace the kept messages", () => {
    const kept = new KeptValidationMessages<string>();
    kept.sync(true, () => []);
    kept.sync(false, () => ["error"]);
    expect(kept.sync(false, () => [])).toBeUndefined();
    expect(kept.sync(true, () => [])).toEqual(["error"]);
  });
});
