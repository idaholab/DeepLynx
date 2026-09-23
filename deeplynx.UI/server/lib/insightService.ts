// server/lib/insightService.ts
//
// Express port of src/app/lib/server_service/insight_services.server.ts.
// Same upstream URL building, auth-header fallback chain, and response
// parsing — the only change is the session source: Next's request-scoped
// `auth()` singleton becomes the Express request's own session via
// getServerSession(req), since there's no per-request React cache here.
import type { Request } from "express";
import { getServerSession } from "../auth.express";
import { backendApiUrl } from "./backendApiUrl";

type SessionWithNestedAccessToken = {
  tokens?: { access_token?: unknown };
};
type SessionWithDirectAccessToken = { accessToken?: unknown };
type InsightAuthSession = SessionWithNestedAccessToken &
  SessionWithDirectAccessToken;

type InsightJsonResult = {
  upstreamResponse: Response;
  responseBody: unknown;
};

type InsightModelConfigQuery = {
  languageModelConfigId?: number;
  embeddingModelConfigId?: number;
  vlmModelConfigId?: number;
};

function extractAccessToken(session: unknown): string | null {
  if (typeof session !== "object" || session === null) return null;

  const nestedTokenContainer = (session as SessionWithNestedAccessToken).tokens;
  if (
    typeof nestedTokenContainer === "object" &&
    nestedTokenContainer !== null
  ) {
    const accessToken = nestedTokenContainer.access_token;
    if (typeof accessToken === "string") return accessToken;
  }

  const directAccessToken = (session as SessionWithDirectAccessToken)
    .accessToken;
  return typeof directAccessToken === "string" ? directAccessToken : null;
}

async function getAuthHeaders(
  req: Request,
  contentType = true,
): Promise<HeadersInit> {
  const session = (await getServerSession(req).catch(
    () => null,
  )) as InsightAuthSession | null;
  const token =
    extractAccessToken(session) ??
    process.env.BACKEND_SERVICE_TOKEN ??
    process.env.SERVICE_TOKEN ??
    "";

  return {
    Accept: "application/json",
    ...(contentType ? { "Content-Type": "application/json" } : {}),
    ...(token ? { Authorization: `Bearer ${token}` } : {}),
  };
}

function buildInsightUrl(
  organizationId: number,
  projectId: number,
  path: string,
  query?: Record<string, number | undefined>,
) {
  const qs = new URLSearchParams();
  Object.entries(query ?? {}).forEach(([key, value]) => {
    if (value !== undefined) qs.set(key, String(value));
  });

  const suffix = qs.toString() ? `?${qs.toString()}` : "";
  return backendApiUrl(
    `organizations/${organizationId}/projects/${projectId}/insight${path}${suffix}`,
  );
}

async function parseJsonOrTextResponseBody(response: Response) {
  const text = await response.text();
  if (!text) return null;
  try {
    return JSON.parse(text);
  } catch {
    return { message: text };
  }
}

export function getInsightErrorMessage(
  fallbackMessage: string,
  error: unknown,
): string {
  return error instanceof Error ? error.message : fallbackMessage;
}

export async function queueInsightUpload(
  req: Request,
  organizationId: number,
  projectId: number,
  requestBody: unknown,
  modelConfigQuery?: Pick<
    InsightModelConfigQuery,
    "vlmModelConfigId" | "embeddingModelConfigId"
  >,
): Promise<InsightJsonResult> {
  const upstreamResponse = await fetch(
    buildInsightUrl(organizationId, projectId, "/upload", modelConfigQuery),
    {
      method: "POST",
      headers: await getAuthHeaders(req),
      body: JSON.stringify(requestBody),
      cache: "no-store",
    },
  );

  return {
    upstreamResponse,
    responseBody: await parseJsonOrTextResponseBody(upstreamResponse.clone()),
  };
}

export async function streamInsightQuery(
  req: Request,
  organizationId: number,
  projectId: number,
  requestBody: unknown,
  modelConfigQuery?: Pick<
    InsightModelConfigQuery,
    "languageModelConfigId" | "embeddingModelConfigId"
  >,
): Promise<Response> {
  return fetch(
    buildInsightUrl(organizationId, projectId, "/query", modelConfigQuery),
    {
      method: "POST",
      headers: await getAuthHeaders(req),
      body: JSON.stringify(requestBody),
      cache: "no-store",
    },
  );
}

export async function fetchInsightIngestionStatus(
  req: Request,
  organizationId: number,
  projectId: number,
  fileId: number,
): Promise<InsightJsonResult> {
  const upstreamResponse = await fetch(
    buildInsightUrl(organizationId, projectId, `/ingestion_status/${fileId}`),
    {
      method: "GET",
      headers: await getAuthHeaders(req, false),
      cache: "no-store",
    },
  );

  return {
    upstreamResponse,
    responseBody: await parseJsonOrTextResponseBody(upstreamResponse.clone()),
  };
}

export async function fetchInsightEndpointHealth(
  req: Request,
  organizationId: number,
  projectId: number,
  requestBody: unknown,
): Promise<InsightJsonResult> {
  const upstreamResponse = await fetch(
    buildInsightUrl(organizationId, projectId, "/endpoint_health"),
    {
      method: "POST",
      headers: await getAuthHeaders(req),
      body: JSON.stringify(requestBody),
      cache: "no-store",
    },
  );

  return {
    upstreamResponse,
    responseBody: await parseJsonOrTextResponseBody(upstreamResponse.clone()),
  };
}
