import tseslint from "typescript-eslint";
import reactHooks from "eslint-plugin-react-hooks";
import react from "eslint-plugin-react";
import fs from "node:fs";

// Feature boundaries: src/features/<a>/** may import from shared/ and core/,
// never from another feature. (Built-in no-restricted-imports is used
// instead of import/no-restricted-paths so no extra plugin/resolver is
// needed; cross-unit imports use the @/ alias, which this rule matches.)
const features = fs
  .readdirSync(new URL("./src/features", import.meta.url), { withFileTypes: true })
  .filter((d) => d.isDirectory())
  .map((d) => d.name);
const featureBoundaries = features.map((name) => ({
  files: [`src/features/${name}/**/*.{ts,tsx}`],
  rules: {
    "no-restricted-imports": [
      "error",
      {
        patterns: [
          {
            group: ["@/features/*", `!@/features/${name}`, "../../features/*", "../../../features/*"],
            message:
              "A feature must not import from another feature. Move shared code to src/shared/.",
          },
        ],
      },
    ],
  },
}));

// eslint-config-next's defaults were considerably more lenient than
// typescript-eslint's/eslint's own "recommended" presets (no-explicit-any,
// no-empty-pattern, prefer-const, etc. were not enforced). Turning those
// presets on here would surface tens of thousands of pre-existing findings
// unrelated to the Next-to-Vite migration — out of scope per the migration
// plan ("do not combine the migration with ... UI cleanup ... or component
// refactoring"). This keeps only what eslint-config-next actually enforced
// plus the two rules that config already turned off.
export default tseslint.config(
  {
    ignores: [
      "dist",
      "dist-server",
      "node_modules",
      "playwright-report",
      "test-results",
    ],
  },
  {
    files: ["**/*.{ts,tsx}"],
    languageOptions: { parser: tseslint.parser },
    plugins: {
      "@typescript-eslint": tseslint.plugin,
      "react-hooks": reactHooks,
      react,
    },
    rules: {
      ...reactHooks.configs.recommended.rules,
      "react/no-unescaped-entities": "off",
      "@typescript-eslint/no-unused-vars": "off",
    },
  },
  ...featureBoundaries,
);
