// server/routes/insight.ts
//
// Express port of src/app/api/insight/{endpoint-health,query,status/[recordId],upload}
// route.ts files. Same validation, status codes, and JSON/stream response
// shapes. Note: the client already calls the backend directly through the
// axios seam (client_service/insight_services.client.ts) — these routes are
// currently unreferenced by the SPA, ported for parity with the Next route
// table rather than because anything still calls them.
import { Router } from "express";
import { Readable } from "node:stream";
import {
  fetchInsightEndpointHealth,
  fetchInsightIngestionStatus,
  getInsightErrorMessage,
  queueInsightUpload,
  streamInsightQuery,
} from "../lib/insightService";

export const insightRouter = Router();

function parseRequiredId(value: string | undefined): number | null {
  const id = Number(value);
  return Number.isFinite(id) && id > 0 ? id : null;
}

insightRouter.post("/insight/endpoint-health", async (req, res) => {
  try {
    const organizationId = parseRequiredId(req.query.organizationId as string | undefined);
    const projectId = parseRequiredId(req.query.projectId as string | undefined);

    if (organizationId === null) {
      return res.status(400).json({ message: "Invalid organizationId" });
    }
    if (projectId === null) {
      return res.status(400).json({ message: "Invalid projectId" });
    }

    const { upstreamResponse, responseBody } = await fetchInsightEndpointHealth(
      req,
      organizationId,
      projectId,
      req.body,
    );

    if (!upstreamResponse.ok) {
      return res.status(upstreamResponse.status).json({
        message: "Insight endpoint health check failed",
        status: upstreamResponse.status,
        details: responseBody,
      });
    }

    return res.status(upstreamResponse.status).json(responseBody);
  } catch (error) {
    console.error("Insight endpoint health proxy error:", error);
    return res.status(500).json({
      message: getInsightErrorMessage("Unexpected insight endpoint health proxy error", error),
    });
  }
});

insightRouter.post("/insight/query", async (req, res) => {
  try {
    const organizationId = parseRequiredId(req.query.organizationId as string | undefined);
    const projectId = parseRequiredId(req.query.projectId as string | undefined);

    if (organizationId === null) {
      return res.status(400).json({ message: "Invalid organizationId" });
    }
    if (projectId === null) {
      return res.status(400).json({ message: "Invalid projectId" });
    }

    const languageModelConfigId = req.query.languageModelConfigId
      ? Number(req.query.languageModelConfigId)
      : undefined;
    const embeddingModelConfigId = req.query.embeddingModelConfigId
      ? Number(req.query.embeddingModelConfigId)
      : undefined;

    const upstreamResponse = await streamInsightQuery(
      req,
      organizationId,
      projectId,
      req.body,
      { languageModelConfigId, embeddingModelConfigId },
    );

    if (!upstreamResponse.ok) {
      const upstreamErrorText = await upstreamResponse.text();
      return res.status(upstreamResponse.status).json({
        message: "Insight query failed",
        status: upstreamResponse.status,
        details: upstreamErrorText || null,
      });
    }

    if (!upstreamResponse.body) {
      return res.status(502).json({ message: "Insight returned no response body" });
    }

    res.status(upstreamResponse.status);
    res.set(
      "Content-Type",
      upstreamResponse.headers.get("content-type") || "text/plain; charset=utf-8",
    );
    res.set("Cache-Control", "no-store");
    Readable.fromWeb(upstreamResponse.body as any).pipe(res);
  } catch (error) {
    console.error("Insight query proxy error:", error);
    return res.status(500).json({
      message: getInsightErrorMessage("Unexpected insight proxy error", error),
    });
  }
});

insightRouter.get("/insight/status/:recordId", async (req, res) => {
  try {
    const organizationId = parseRequiredId(req.query.organizationId as string | undefined);
    const projectId = parseRequiredId(req.query.projectId as string | undefined);

    if (organizationId === null) {
      return res.status(400).json({ message: "Invalid organizationId" });
    }
    if (projectId === null) {
      return res.status(400).json({ message: "Invalid projectId" });
    }

    const recordId = parseRequiredId(req.params.recordId);
    if (recordId === null) {
      return res.status(400).json({ message: "Invalid recordId" });
    }

    const { upstreamResponse, responseBody } = await fetchInsightIngestionStatus(
      req,
      organizationId,
      projectId,
      recordId,
    );

    if (!upstreamResponse.ok) {
      return res.status(upstreamResponse.status).json({
        message: "Insight status check failed",
        status: upstreamResponse.status,
        details: responseBody,
      });
    }

    return res.status(upstreamResponse.status).json(responseBody);
  } catch (error) {
    console.error("Insight status proxy error:", error);
    return res.status(500).json({
      message: getInsightErrorMessage("Unexpected insight status proxy error", error),
    });
  }
});

insightRouter.post("/insight/upload", async (req, res) => {
  try {
    const organizationId = parseRequiredId(req.query.organizationId as string | undefined);
    const projectId = parseRequiredId(req.query.projectId as string | undefined);

    if (organizationId === null) {
      return res.status(400).json({ message: "Invalid organizationId" });
    }
    if (projectId === null) {
      return res.status(400).json({ message: "Invalid projectId" });
    }

    const vlmModelConfigId = req.query.vlmModelConfigId
      ? Number(req.query.vlmModelConfigId)
      : undefined;
    const embeddingModelConfigId = req.query.embeddingModelConfigId
      ? Number(req.query.embeddingModelConfigId)
      : undefined;

    const { upstreamResponse, responseBody } = await queueInsightUpload(
      req,
      organizationId,
      projectId,
      req.body,
      { vlmModelConfigId, embeddingModelConfigId },
    );

    if (!upstreamResponse.ok) {
      return res.status(upstreamResponse.status).json({
        message: "Insight upload failed",
        status: upstreamResponse.status,
        details: responseBody,
      });
    }

    return res.status(upstreamResponse.status).json(responseBody);
  } catch (error) {
    console.error("Insight upload proxy error:", error);
    return res.status(500).json({
      message: getInsightErrorMessage("Unexpected insight upload proxy error", error),
    });
  }
});
