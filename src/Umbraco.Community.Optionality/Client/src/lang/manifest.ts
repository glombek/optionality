export const manifests: Array<UmbExtensionManifest> = [
  {
    type: "localization",
    alias: "Umbraco.Community.Optionality.Localization.En",
    name: "Optionality English",
    meta: { culture: "en" },
    js: () => import("./en.js"),
  },
];
