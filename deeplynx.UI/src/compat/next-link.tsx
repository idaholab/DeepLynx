// Vite-compatible replacement for `next/link`'s default export, aliased in
// vite.config.ts. Internal hrefs navigate via React Router; external URLs,
// `target`, `download`, and plain anchors keep native <a> behavior.
import { forwardRef } from "react";
import type { AnchorHTMLAttributes, ReactNode } from "react";
import { Link as RouterLink } from "react-router-dom";

type NextLinkHref = string | { pathname: string; query?: Record<string, string | number | boolean | undefined> };

interface NextLinkProps
  extends Omit<AnchorHTMLAttributes<HTMLAnchorElement>, "href"> {
  href: NextLinkHref;
  children?: ReactNode;
  prefetch?: boolean;
  replace?: boolean;
  scroll?: boolean;
}

function resolveHref(href: NextLinkHref): string {
  if (typeof href === "string") return href;
  const search = href.query
    ? "?" +
      new URLSearchParams(
        Object.entries(href.query).filter(([, v]) => v !== undefined) as [
          string,
          string,
        ][],
      ).toString()
    : "";
  return `${href.pathname}${search}`;
}

function isInternal(href: string): boolean {
  return href.startsWith("/") || href.startsWith("#");
}

const Link = forwardRef<HTMLAnchorElement, NextLinkProps>(function Link(
  { href, replace, prefetch: _prefetch, scroll, children, ...rest },
  ref,
) {
  const resolved = resolveHref(href);

  if (!isInternal(resolved)) {
    return (
      <a ref={ref} href={resolved} {...rest}>
        {children}
      </a>
    );
  }

  return (
    <RouterLink
      ref={ref}
      to={resolved}
      replace={replace}
      preventScrollReset={scroll === false}
      {...rest}
    >
      {children}
    </RouterLink>
  );
});

export default Link;
