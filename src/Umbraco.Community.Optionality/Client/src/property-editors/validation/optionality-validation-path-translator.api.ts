import { UmbControllerBase } from "@umbraco-cms/backoffice/class-api";
import {
  UmbValidationPropertyPathTranslationController,
  umbScopeMapperForJsonPaths,
  type UmbPropertyValidationPathTranslator,
} from "@umbraco-cms/backoffice/validation";
import type { UmbPropertyValueDataPotentiallyWithEditorAlias } from "@umbraco-cms/backoffice/property";

interface OptionalityValue {
  hasValue?: boolean;
  value?: unknown;
}

/**
 * The wrapped editor's alias, from its value. A block editor's value keeps its blocks' layout under its
 * editor's alias, e.g. `{ "layout": { "Umbraco.BlockList": [...] }, ... }`.
 */
function wrappedEditorAlias(value: unknown): string | undefined {
  const layout = (value as { layout?: unknown } | null | undefined)?.layout;
  if (!layout || typeof layout !== "object") {
    return undefined;
  }
  const aliases = Object.keys(layout);
  return aliases.length === 1 ? aliases[0] : undefined;
}

/**
 * The server reports a wrapped block editor's errors under the envelope's `value`, with indexes, e.g.
 * `$.value.contentData[1].values[0].value`. The wrapped editor's own translator turns the indexes into
 * the queries (by block key and property alias) that its blocks' fields listen for.
 */
export class OptionalityValidationPathTranslator
  extends UmbControllerBase
  implements UmbPropertyValidationPathTranslator<unknown>
{
  async translate(paths: Array<string>, data: UmbPropertyValueDataPotentiallyWithEditorAlias<unknown>) {
    const innerValue = (data.value as OptionalityValue | null | undefined)?.value;
    const editorAlias = wrappedEditorAlias(innerValue);
    if (!editorAlias) {
      return paths;
    }
    return await umbScopeMapperForJsonPaths(paths, "$.value", async (innerPaths) => {
      const translator = new UmbValidationPropertyPathTranslationController(this);
      const translated = await translator.translateProperty(innerPaths, { ...data, editorAlias, value: innerValue });
      translator.destroy();
      return translated;
    });
  }
}

export { OptionalityValidationPathTranslator as api };
