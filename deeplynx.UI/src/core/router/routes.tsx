// src/core/router/routes.tsx
//
// Turns routeTable.ts into the react-router RouteObject[] createBrowserRouter
// runs. This file owns no path segments of its own — see routeTable.ts to
// add, rename or move a route. Kept separate from routeTable.ts because
// createBrowserRouter touches `window`, which the table itself must stay
// free of so it can be imported under Node (see paths.ts's unit test).
import { createBrowserRouter, type RouteObject } from "react-router-dom";
import { routeTable, type RouteNode } from "@/core/router/routeTable";

function toRouteObjects(tree: Record<string, RouteNode>): RouteObject[] {
  return Object.values(tree).map(
    ({ children, ...rest }) =>
      ({
        ...rest,
        ...(children ? { children: toRouteObjects(children) } : {}),
        // RouteObject is a discriminated union on `index` (true vs. false |
        // undefined) so that `children` and `index: true` can't coexist on
        // the same object's *type*. routeTable.tsx's RouteNode doesn't make
        // that distinction — it's a plain data shape, not the union — so the
        // mapped result needs this cast; the data itself never actually sets
        // both `index` and `children` on one node.
      }) as RouteObject,
  );
}

export const router = createBrowserRouter(toRouteObjects(routeTable));
