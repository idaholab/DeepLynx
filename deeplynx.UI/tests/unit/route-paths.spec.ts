// tests/unit/route-paths.spec.ts
//
// Guards the single-source-of-truth relationship between routeTable.tsx and
// paths.ts: every generated builder must round-trip through matchPath() back
// to the same params it was built with, and no two route names may collapse
// onto the same pattern (which would make them ambiguous to the router).
// This also proves routeTable.tsx has no browser-only side effects, since
// importing it (transitively, via paths.ts) is exactly what this file does.
import { expect, test } from "@playwright/test";
import { matchPath, type PathParam } from "react-router-dom";
import { PATTERNS, paths } from "@/core/router/paths";
import { routeTable, type RouteNode } from "@/core/router/routeTable";

// Sample param values, keyed by the segment name as it appears in a pattern
// (e.g. ":orgId" -> "orgId"). Covers every dynamic segment used anywhere in
// routeTable.tsx.
const SAMPLE_PARAMS: Record<string, string> = {
  orgId: "42",
  projectId: "7",
  recordId: "123",
  collectionId: "99",
};

function paramsForPattern(pattern: string): Record<string, string> {
  const names = pattern.match(/:[A-Za-z0-9_]+/g) ?? [];
  const params: Record<string, string> = {};
  for (const name of names) {
    const key = name.slice(1);
    params[key] = SAMPLE_PARAMS[key] ?? "1";
  }
  return params;
}

// Index routes intentionally share their parent's pattern (that's what
// "index" means — it renders at the parent's own URL), and the catch-all
// "*" isn't a URL anyone builds a link to. Both are collected here so the
// generic checks below can skip them without hardcoding route names.
const indexNames = new Set<string>();
const wildcardNames = new Set<string>();
(function collectSpecialCases(tree: Record<string, RouteNode>) {
  for (const [name, node] of Object.entries(tree)) {
    if (node.index) indexNames.add(name);
    if (node.path === "*") wildcardNames.add(name);
    if (node.children) collectSpecialCases(node.children);
  }
})(routeTable);

test.describe("generated route paths", () => {
  for (const [name, pattern] of Object.entries(PATTERNS)) {
    if (wildcardNames.has(name)) continue;

    test(`paths.${name} round-trips through matchPath`, () => {
      const params = paramsForPattern(pattern as string);
      const builder = paths[name as keyof typeof paths] as (
        p?: Record<string, string>,
      ) => string;
      const url = Object.keys(params).length ? builder(params) : builder();

      const match = matchPath(pattern as string, url);
      expect(match, `no match for ${name} (${pattern}) -> ${url}`).not.toBeNull();
      expect(match!.params).toEqual(params);
    });
  }

  test("no two non-index route names resolve to the same pattern", () => {
    const seen = new Map<string, string>();
    for (const [name, pattern] of Object.entries(PATTERNS)) {
      if (indexNames.has(name)) continue; // expected to alias their parent
      const existing = seen.get(pattern as string);
      expect(
        existing,
        `routes "${existing}" and "${name}" both resolve to pattern "${pattern}"`,
      ).toBeUndefined();
      seen.set(pattern as string, name);
    }
  });

  test("every routeTable leaf/branch name has a generated pattern", () => {
    const names = new Set<string>();
    function walk(tree: Record<string, RouteNode>) {
      for (const [name, node] of Object.entries(tree)) {
        names.add(name);
        if (node.children) walk(node.children);
      }
    }
    walk(routeTable);

    for (const name of names) {
      expect(PATTERNS, `missing pattern for route "${name}"`).toHaveProperty(name);
    }
  });
});

// Compile-time check (not a runtime assertion): PathParam<Pattern> for a
// param-bearing route must not be `never`, which is what the pre-"as const"
// bug collapsed every builder to. If this ever regresses, TypeScript — not
// this test — will fail to compile.
type _AssertRecordHasParam = PathParam<(typeof PATTERNS)["record"]>;
const _check: _AssertRecordHasParam = "orgId";
void _check;
