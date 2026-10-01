// src/core/router/paths.ts
//
// Generates a link builder and a matcher pattern for every named route in
// routeTable.ts — the single source of truth for the URL scheme. Nothing
// here restates a path segment: PATTERNS is produced by walking the table
// and joining each node's `path` with its ancestors'. If you need a new
// link builder, add the route to routeTable.ts; one shows up here for free.
import { generatePath, type PathParam } from "react-router-dom";
import { routeTable, type RouteNode } from "@/core/router/routeTable";

type Id = string | number;

type Tree = Record<string, RouteNode>;

// Top-level table entries (home, selectOrg, loginSignin, ..., notFound) spell
// their `path` as a full absolute path (or "*"), matching how they're passed
// to createBrowserRouter as siblings with no shared parent — so their
// pattern is the path verbatim, not joined onto (an always-empty) prefix.
function isAbsolute(segment: string): boolean {
  return segment.startsWith("/") || segment === "*";
}

function join(prefix: string, segment: string | undefined): string {
  if (!segment) return prefix;
  if (isAbsolute(segment)) return segment;
  // Strip a trailing "/" so joining onto the root pattern ("/") doesn't
  // double up into "//segment" — only the root itself has one.
  const base = prefix.endsWith("/") ? prefix.slice(0, -1) : prefix;
  return `${base}/${segment}`;
}

function collectPatterns(tree: Tree, prefix: string, out: Record<string, string>): void {
  for (const [name, node] of Object.entries(tree)) {
    const pattern = node.index ? prefix : join(prefix, node.path);
    out[name] = pattern;
    if (node.children) {
      collectPatterns(node.children, pattern, out);
    }
  }
}

// ---- Types: derive each route's full pattern string, literally, from the
// table's own shape so a builder's required params always match its route. ----

// Mirrors join()'s trailing-slash strip: the root pattern "/" needs treating
// like "" when a child segment is appended, or it doubles up into "//seg".
type StripTrailingSlash<P extends string> = P extends "/" ? "" : P;

type NodePattern<N extends RouteNode, Prefix extends string> = N extends { index: true }
  ? Prefix
  : N["path"] extends string
    ? N["path"] extends `/${string}` | "*"
      ? N["path"]
      : StripTrailingSlash<Prefix> extends ""
        ? `/${N["path"]}`
        : `${StripTrailingSlash<Prefix>}/${N["path"]}`
    : Prefix;

type UnionToIntersection<U> = (U extends unknown ? (k: U) => void : never) extends (
  k: infer I,
) => void
  ? I
  : never;

type FlattenTree<T extends Tree, Prefix extends string> = UnionToIntersection<
  {
    [K in keyof T]: Record<K, NodePattern<T[K], Prefix>> &
      (T[K] extends { children: Tree }
        ? FlattenTree<T[K]["children"], NodePattern<T[K], Prefix>>
        : // eslint-disable-next-line @typescript-eslint/no-empty-object-type
          {});
  }[keyof T]
>;

type FlatRoutes = FlattenTree<typeof routeTable, "">;

// Runtime map of route name -> absolute pattern, e.g. PATTERNS.record ===
// "/organizations/:orgId/projects/:projectId/records/:recordId". Used by
// matchPath() call sites (layouts.tsx) as well as by the builders below.
export const PATTERNS: FlatRoutes = (() => {
  const out: Record<string, string> = {};
  collectPatterns(routeTable, "", out);
  return out as FlatRoutes;
})();

type BuilderParams<Pattern extends string> = Record<PathParam<Pattern>, Id>;

type Paths = {
  [K in keyof FlatRoutes]: PathParam<FlatRoutes[K]> extends never
    ? () => string
    : (params: BuilderParams<FlatRoutes[K]>) => string;
};

function makeBuilder(pattern: string) {
  return (params?: Record<string, Id>) => {
    if (!params) return pattern;
    const stringified: Record<string, string> = {};
    for (const key of Object.keys(params)) {
      stringified[key] = String(params[key]);
    }
    return generatePath(pattern, stringified);
  };
}

// `paths.<routeName>(params)` — the single way the app should ever build a
// link into a named route. See routeTable.ts for the route names.
export const paths: Paths = Object.fromEntries(
  Object.entries(PATTERNS).map(([name, pattern]) => [name, makeBuilder(pattern as string)]),
) as unknown as Paths;
