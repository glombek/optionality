export const manifests: Array<UmbExtensionManifest> = [
  {
    name: "Umbraco Community Optionality Entrypoint",
    alias: "Umbraco.Community.Optionality.Entrypoint",
    type: "backofficeEntryPoint",
    js: () => import("./entrypoint.js"),
  },
];
