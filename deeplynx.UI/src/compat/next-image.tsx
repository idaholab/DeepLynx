// Vite-compatible replacement for `next/image`'s default export, aliased in
// vite.config.ts. This repo runs no image optimizer, so this renders a plain
// <img>, preserving the props actually used: fill, sizes, priority (mapped to
// fetchPriority/loading), width/height, onError, className, style.
import { forwardRef } from "react";
import type { ImgHTMLAttributes } from "react";

interface NextImageProps
  extends Omit<ImgHTMLAttributes<HTMLImageElement>, "src" | "width" | "height"> {
  src: string;
  alt: string;
  width?: number | string;
  height?: number | string;
  fill?: boolean;
  priority?: boolean;
  sizes?: string;
  unoptimized?: boolean;
}

const Image = forwardRef<HTMLImageElement, NextImageProps>(function Image(
  { fill, priority, unoptimized: _unoptimized, style, ...rest },
  ref,
) {
  // Position only — object-fit is left to the caller's className/style
  // (every current usage already sets it, e.g. `object-contain`).
  const fillStyle = fill
    ? {
        position: "absolute" as const,
        height: "100%",
        width: "100%",
        left: 0,
        top: 0,
        right: 0,
        bottom: 0,
      }
    : undefined;

  return (
    <img
      ref={ref}
      style={{ ...fillStyle, ...style }}
      loading={priority ? "eager" : "lazy"}
      fetchPriority={priority ? "high" : "auto"}
      {...rest}
    />
  );
});

export default Image;
