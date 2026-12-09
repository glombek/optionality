import { manifests as propertyEditors } from "./property-editors/manifest.js";

// Loaded from umbraco-package.json; collects every manifest the package registers.
export const manifests: Array<UmbExtensionManifest> = [...propertyEditors];
