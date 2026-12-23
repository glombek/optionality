/** The value an Optionality property stores: whether it's set, and the wrapped editor's own value. */
export interface OptionalityValue {
  hasValue: boolean;
  value: unknown;
}

/** The layout's editor alias, if `holder` has a layout for exactly one editor. */
function layoutAlias(holder: unknown): string | undefined {
  const layout = (holder as { layout?: unknown } | null | undefined)?.layout;
  if (!layout || typeof layout !== "object") {
    return undefined;
  }
  const aliases = Object.keys(layout);
  return aliases.length === 1 ? aliases[0] : undefined;
}

/**
 * The wrapped editor's alias, from its value, for the editors whose blocks need handling through
 * Optionality. A block editor's value keeps its blocks' layout under its editor's alias, e.g.
 * `{ "layout": { "Umbraco.BlockList": [...] }, ... }`, and rich text keeps it in its `blocks`, e.g.
 * `{ "markup": "...", "blocks": { "layout": { "Umbraco.RichText": [...] }, ... } }`.
 */
export function wrappedEditorAlias(value: unknown): string | undefined {
  return layoutAlias(value) ?? layoutAlias((value as { blocks?: unknown } | null | undefined)?.blocks);
}
