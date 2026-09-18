// next.config.ts
import type { NextConfig } from "next";
import path from "path";

const nextConfig: NextConfig = {
  output: "standalone",
  turbopack: {
    // Keep module resolution scoped to this UI application when sibling lockfiles exist.
    root: path.resolve(__dirname),
  },
};

export default nextConfig;