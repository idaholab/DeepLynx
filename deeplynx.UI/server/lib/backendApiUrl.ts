// server/lib/backendApiUrl.ts
//
// Express port of src/app/lib/server_service/backend-api-url.server.ts —
// identical logic, minus the "server-only" import guard (meaningless outside
// a Next bundle; this file only ever runs on the Node host).
import { appendNexusApiPath, withNexusApiVersion } from "../../src/shared/lib/apiVersion";

let backendApiBaseUrl: string | null = null;

export function getBackendApiBaseUrl(): string {
  if (backendApiBaseUrl) return backendApiBaseUrl;

  const configuredUrl = process.env.BACKEND_BASE_URL;
  if (!configuredUrl) {
    throw new Error("[ENV] BACKEND_BASE_URL is not set");
  }
  if (!/^https?:\/\//.test(configuredUrl)) {
    throw new Error(
      `[ENV] BACKEND_BASE_URL must start with http(s):// (got "${configuredUrl}")`,
    );
  }

  backendApiBaseUrl = withNexusApiVersion(configuredUrl);
  return backendApiBaseUrl;
}

export function backendApiUrl(path: string): string {
  return appendNexusApiPath(getBackendApiBaseUrl(), path);
}
