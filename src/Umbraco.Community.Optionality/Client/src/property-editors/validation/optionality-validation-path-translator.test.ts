import { beforeAll, describe, expect, test } from "vitest";
import { umbExtensionsRegistry } from "@umbraco-cms/backoffice/extension-registry";
import { manifests as blockListValidation } from "@umbraco-cms-dist/packages/block/block-list/validation/manifests.js";
import { createTestHost } from "../../test/test-host.js";
import { OptionalityValidationPathTranslator } from "./optionality-validation-path-translator.api.js";

const TEXT_BLOCK = "6f1a4f3c-1d0e-4a57-9d36-1f0b6b0c0001";
const QUOTE_BLOCK = "6f1a4f3c-1d0e-4a57-9d36-1f0b6b0c0002";

/** A wrapped Block List as the server sends it, with a text block and a quote block. */
const blockList = {
  layout: { "Umbraco.BlockList": [{ contentKey: TEXT_BLOCK }, { contentKey: QUOTE_BLOCK }] },
  contentData: [
    { key: TEXT_BLOCK, contentTypeKey: "t", values: [{ alias: "text", culture: null, segment: null, value: "Hi" }] },
    {
      key: QUOTE_BLOCK,
      contentTypeKey: "q",
      values: [
        { alias: "quote", culture: null, segment: null, value: "A quote" },
        { alias: "author", culture: null, segment: null, value: "ada" },
      ],
    },
  ],
  settingsData: [],
  expose: [],
};

function translate(paths: Array<string>, value: unknown) {
  const translator = new OptionalityValidationPathTranslator(createTestHost());
  return translator.translate(paths, { alias: "blocks", editorAlias: "Umbraco.Community.Optionality", value });
}

describe("OptionalityValidationPathTranslator", () => {
  beforeAll(() => {
    // Umbraco's own Block List translator, which the wrapped editor's paths are handed to.
    umbExtensionsRegistry.registerMany(blockListValidation);
  });

  test("turns a wrapped Block List's indexes into the queries its fields listen for", async () => {
    // As the server reports a wrapped block's field (see OptionalityBlockValidationPathTests in the .NET tests).
    const paths = await translate(["$.value.value.contentData[1].values[1].value"], { hasValue: true, value: blockList });
    expect(paths).toEqual([
      `$.value.value.contentData[?(@.key == '${QUOTE_BLOCK}')].values[?(@.alias == 'author' && @.culture == null && @.segment == null)].value`,
    ]);
  });

  test("leaves paths outside the wrapped value as they are", async () => {
    const paths = await translate(["$.value", "$.value.value.contentData[0].values[0].value"], {
      hasValue: true,
      value: blockList,
    });
    expect(paths[0]).toBe("$.value");
    expect(paths[1]).toContain(`contentData[?(@.key == '${TEXT_BLOCK}')]`);
  });

  test("leaves the paths of a wrapped editor that isn't a block editor as they are", async () => {
    const paths = ["$.value.value"];
    expect(await translate(paths, { hasValue: true, value: "text" })).toEqual(paths);
    expect(await translate(paths, undefined)).toEqual(paths);
  });
});
