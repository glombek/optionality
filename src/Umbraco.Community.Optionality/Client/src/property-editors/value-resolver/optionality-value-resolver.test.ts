import { afterEach, beforeAll, describe, expect, test } from "vitest";
import { umbExtensionsRegistry } from "@umbraco-cms/backoffice/extension-registry";
import { UmbPropertyValueCloneController } from "@umbraco-cms/backoffice/property";
import { manifests as blockListCloner } from "@umbraco-cms-dist/packages/block/block-list/property-value-cloner/manifests.js";
import { manifests as blockListEditor } from "@umbraco-cms-dist/packages/block/block-list/property-editors/block-list-editor/manifests.js";
import { manifests as richTextCloner } from "@umbraco-cms-dist/packages/block/block-rte/property-value-cloner/manifests.js";
import { manifest as richTextResolver } from "@umbraco-cms-dist/packages/rte/property-value-resolver/manifest.js";
import { manifests as optionality } from "../manifest.js";
import { createTestHost } from "../../test/test-host.js";

const OUTER_BLOCK = "00000000-0000-4000-8000-00000000000a";
const INNER_BLOCK = "00000000-0000-4000-8000-00000000000b";

interface BlockListValue {
  layout: { "Umbraco.BlockList": Array<{ contentKey: string }> };
  contentData: Array<{ key: string; values: Array<{ alias: string; editorAlias: string; value: unknown }> }>;
  expose: Array<{ contentKey: string }>;
}

function blockList(key: string, values: BlockListValue["contentData"][number]["values"]): BlockListValue {
  return {
    layout: { "Umbraco.BlockList": [{ contentKey: key }] },
    contentData: [{ key, values }],
    expose: [{ contentKey: key }],
  };
}

/**
 * A Block List whose block holds an Optionality property wrapping another Block List, as copied to the
 * clipboard from the outer Block List.
 */
const outer = {
  alias: "outer",
  editorAlias: "Umbraco.BlockList",
  value: blockList(OUTER_BLOCK, [
    {
      alias: "wrapped",
      editorAlias: "Umbraco.Community.Optionality",
      value: {
        hasValue: true,
        value: blockList(INNER_BLOCK, [{ alias: "text", editorAlias: "Umbraco.TextBox", value: "Hi" }]),
      },
    },
  ]),
};

const optionalityResolver = optionality.filter((manifest) => manifest.type === "propertyValueResolver");

async function cloneInner() {
  const cloned = await new UmbPropertyValueCloneController(createTestHost()).clone(structuredClone(outer));
  const value = cloned.value as BlockListValue;
  const wrapped = value.contentData[0].values[0].value as { hasValue: boolean; value: BlockListValue };
  return { outerKey: value.contentData[0].key, wrapped };
}

describe("OptionalityValueResolver", () => {
  beforeAll(() => {
    // Umbraco's own Block List cloner and resolver, as the backoffice registers them.
    umbExtensionsRegistry.registerMany([
      ...blockListCloner,
      ...blockListEditor.filter((manifest) => manifest.type === "propertyValueResolver"),
      ...richTextCloner,
      richTextResolver,
    ]);
  });

  afterEach(() => {
    umbExtensionsRegistry.unregisterMany(optionalityResolver.map((manifest) => manifest.alias));
  });

  test("without it, copying the outer block keeps the wrapped Block List's block keys", async () => {
    const { outerKey, wrapped } = await cloneInner();
    expect(outerKey).not.toBe(OUTER_BLOCK);
    expect(wrapped.value.contentData[0].key).toBe(INNER_BLOCK);
  });

  test("copying the outer block gives the wrapped Block List's blocks new keys", async () => {
    umbExtensionsRegistry.registerMany(optionalityResolver);
    const { outerKey, wrapped } = await cloneInner();
    expect(outerKey).not.toBe(OUTER_BLOCK);
    const innerKey = wrapped.value.contentData[0].key;
    expect(innerKey).not.toBe(INNER_BLOCK);
    expect(innerKey).toMatch(/^[0-9a-f-]{36}$/);
    // The layout and expose follow the new key, and the rest of the value is kept.
    expect(wrapped.value.layout["Umbraco.BlockList"][0].contentKey).toBe(innerKey);
    expect(wrapped.value.expose[0].contentKey).toBe(innerKey);
    expect(wrapped.hasValue).toBe(true);
    expect(wrapped.value.contentData[0].values).toEqual([{ alias: "text", editorAlias: "Umbraco.TextBox", value: "Hi" }]);
  });

  test("keeps an unset value's kept blocks, with new keys too", async () => {
    umbExtensionsRegistry.registerMany(optionalityResolver);
    const unset = structuredClone(outer);
    (unset.value.contentData[0].values[0].value as { hasValue: boolean }).hasValue = false;
    const cloned = await new UmbPropertyValueCloneController(createTestHost()).clone(unset);
    const wrapped = (cloned.value as BlockListValue).contentData[0].values[0].value as { hasValue: boolean; value: BlockListValue };
    expect(wrapped.hasValue).toBe(false);
    expect(wrapped.value.contentData[0].key).not.toBe(INNER_BLOCK);
  });

  test("leaves a wrapped value that isn't a block editor's as it is", async () => {
    umbExtensionsRegistry.registerMany(optionalityResolver);
    const property = { alias: "wrapped", editorAlias: "Umbraco.Community.Optionality", value: { hasValue: true, value: "text" } };
    const cloned = await new UmbPropertyValueCloneController(createTestHost()).clone(structuredClone(property));
    expect(cloned).toEqual(property);
  });
});

const RTE_BLOCK = "00000000-0000-4000-8000-00000000000c";

interface RichTextValue {
  markup: string;
  blocks: {
    layout: { "Umbraco.RichText": Array<{ contentKey: string }> };
    contentData: Array<{ key: string; values: Array<{ alias: string; editorAlias: string; value: unknown }> }>;
    settingsData: Array<unknown>;
    expose: Array<{ contentKey: string }>;
  };
}

/** A Block List whose block holds an Optionality property wrapping Rich Text with a block in it. */
const outerWithRichText = {
  alias: "outer",
  editorAlias: "Umbraco.BlockList",
  value: blockList(OUTER_BLOCK, [
    {
      alias: "wrapped",
      editorAlias: "Umbraco.Community.Optionality",
      value: {
        hasValue: true,
        value: {
          markup: `<p>Before</p><umb-rte-block data-content-key="${RTE_BLOCK}"><!--Umbraco-Block--></umb-rte-block><p>After</p>`,
          blocks: {
            layout: { "Umbraco.RichText": [{ contentKey: RTE_BLOCK }] },
            contentData: [{ key: RTE_BLOCK, values: [{ alias: "heading", editorAlias: "Umbraco.TextBox", value: "Hi" }] }],
            settingsData: [],
            expose: [{ contentKey: RTE_BLOCK }],
          },
        } satisfies RichTextValue,
      },
    },
  ]),
};

describe("OptionalityValueResolver with Rich Text", () => {
  async function cloneRichText() {
    const cloned = await new UmbPropertyValueCloneController(createTestHost()).clone(structuredClone(outerWithRichText));
    const value = cloned.value as BlockListValue;
    return value.contentData[0].values[0].value as { hasValue: boolean; value: RichTextValue };
  }

  afterEach(() => {
    umbExtensionsRegistry.unregisterMany(optionalityResolver.map((manifest) => manifest.alias));
  });

  test("without it, copying the outer block keeps the wrapped Rich Text's block keys", async () => {
    const wrapped = await cloneRichText();
    expect(wrapped.value.blocks.contentData[0].key).toBe(RTE_BLOCK);
  });

  test("copying the outer block gives the blocks in wrapped Rich Text new keys, in the markup too", async () => {
    umbExtensionsRegistry.registerMany(optionalityResolver);
    const wrapped = await cloneRichText();
    const key = wrapped.value.blocks.contentData[0].key;
    expect(key).not.toBe(RTE_BLOCK);
    expect(key).toMatch(/^[0-9a-f-]{36}$/);
    expect(wrapped.value.blocks.layout["Umbraco.RichText"][0].contentKey).toBe(key);
    expect(wrapped.value.blocks.expose[0].contentKey).toBe(key);
    expect(wrapped.value.markup).toContain(`<umb-rte-block data-content-key="${key}">`);
    expect(wrapped.value.markup).not.toContain(RTE_BLOCK);
    expect(wrapped.value.markup).toMatch(/^<p>Before<\/p>.*<p>After<\/p>$/);
    expect(wrapped.hasValue).toBe(true);
    expect(wrapped.value.blocks.contentData[0].values).toEqual([{ alias: "heading", editorAlias: "Umbraco.TextBox", value: "Hi" }]);
  });

  test("leaves wrapped Rich Text without blocks as it is", async () => {
    umbExtensionsRegistry.registerMany(optionalityResolver);
    const property = {
      alias: "wrapped",
      editorAlias: "Umbraco.Community.Optionality",
      value: { hasValue: true, value: { markup: "<p>Hi</p>", blocks: null } },
    };
    const cloned = await new UmbPropertyValueCloneController(createTestHost()).clone(structuredClone(property));
    expect(cloned).toEqual(property);
  });
});
