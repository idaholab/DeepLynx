// Vite-compatible replacement for `next/navigation`, aliased in vite.config.ts.
// Covers the APIs the repository actually uses: useRouter().push/replace/refresh,
// usePathname(), useSearchParams(), useParams(). Route loaders (Phase 4/5) import
// redirect() straight from react-router-dom instead of this shim, since a loader's
// redirect() must be recognized by the router. These two exports exist only for
// call sites outside loaders — e.g. src/app/(home)/page.tsx and next-auth/react's
// internal actions.js — where Next allowed a throw-based redirect/notFound with no
// router context available. A hard navigation is the closest safe equivalent here.
import { useCallback, useMemo } from "react";
import {
  useLocation,
  useNavigate,
  useParams as useRouterParams,
  useSearchParams as useRouterSearchParams,
} from "react-router-dom";

export function redirect(url: string): never {
  window.location.assign(url);
  throw new Error(`NEXT_REDIRECT: ${url}`);
}

export function notFound(): never {
  throw new Error("NEXT_NOT_FOUND");
}

export function useRouter() {
  const navigate = useNavigate();

  const push = useCallback(
    (href: string) => navigate(href),
    [navigate],
  );
  const replace = useCallback(
    (href: string, options?: { scroll?: boolean }) =>
      navigate(href, { replace: true, ...options }),
    [navigate],
  );
  const back = useCallback(() => navigate(-1), [navigate]);
  const forward = useCallback(() => navigate(1), [navigate]);
  // No client-side prefetch cache in Vite/React Router — no-op is harmless.
  const prefetch = useCallback(() => {}, []);
  // No Next server cache to invalidate; a full reload reproduces the semantics
  // of the router.refresh() call sites (revalidate current view's data).
  const refresh = useCallback(() => {
    window.location.reload();
  }, []);

  return useMemo(
    () => ({ push, replace, back, forward, prefetch, refresh }),
    [push, replace, back, forward, prefetch, refresh],
  );
}

export function usePathname(): string {
  return useLocation().pathname;
}

export function useSearchParams(): URLSearchParams {
  const [searchParams] = useRouterSearchParams();
  return searchParams;
}

export function useParams<
  T extends Record<string, string | string[]> = Record<string, string>,
>(): T {
  return useRouterParams() as unknown as T;
}
