import { fileURLToPath } from "node:url";
import { defineConfig } from "vitest/config";

export default defineConfig({
  resolve: {
    alias: {
      // Umbraco's own extensions (e.g. the Block List's cloner), which the package doesn't export, so tests
      // can run the wrapped editors' real code.
      "@umbraco-cms-dist": fileURLToPath(new URL("./node_modules/@umbraco-cms/backoffice/dist-cms", import.meta.url)),
    },
  },
  test: {
    environment: "happy-dom",
    include: ["src/**/*.test.ts"],
  },
});
