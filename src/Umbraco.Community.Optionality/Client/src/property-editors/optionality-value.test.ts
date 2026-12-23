import { describe, expect, test } from "vitest";
import { wrappedEditorAlias } from "./optionality-value.js";

describe("wrappedEditorAlias", () => {
  test("is a block editor's alias, from its layout", () => {
    expect(wrappedEditorAlias({ layout: { "Umbraco.BlockList": [] }, contentData: [] })).toBe("Umbraco.BlockList");
    expect(wrappedEditorAlias({ layout: { "Umbraco.BlockGrid": [] } })).toBe("Umbraco.BlockGrid");
    expect(wrappedEditorAlias({ layout: { "Umbraco.SingleBlock": [] } })).toBe("Umbraco.SingleBlock");
  });

  test("is rich text's alias, from its blocks' layout", () => {
    expect(wrappedEditorAlias({ markup: "<p></p>", blocks: { layout: { "Umbraco.RichText": [] } } })).toBe(
      "Umbraco.RichText",
    );
  });

  test("is nothing for other values", () => {
    for (const value of [undefined, null, "", "text", 0, true, [], {}, { layout: null }, { layout: {} }, { markup: "<p></p>" }]) {
      expect(wrappedEditorAlias(value)).toBeUndefined();
    }
  });

  test("is nothing when the layout has more than one editor", () => {
    expect(wrappedEditorAlias({ layout: { "Umbraco.BlockList": [], "Umbraco.BlockGrid": [] } })).toBeUndefined();
  });
});
