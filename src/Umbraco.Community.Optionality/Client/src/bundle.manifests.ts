import { manifests as propertyEditors } from "./property-editors/manifest.js";
import { manifests as localization } from "./lang/manifest.js";

// Loaded from umbraco-package.json; collects every manifest the package registers.
export const manifests: Array<UmbExtensionManifest> = [...propertyEditors, ...localization];
