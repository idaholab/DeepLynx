// server/routes/debug.ts
//
// Express port of src/app/api/debug-callback and debug-session route.ts.
// Unused by app code today (dev diagnostics only) — mounted only outside
// production, see server/index.ts.
import { Router } from "express";
import { getServerSession } from "../auth.express";

export const debugRouter = Router();

debugRouter.get("/debug-callback", (req, res) => {
  const code = req.query.code;
  const state = req.query.state;
  const error = req.query.error;

  res.json({
    code: !!code,
    state: !!state,
    error: error ?? null,
    timestamp: new Date().toISOString(),
  });
});

debugRouter.get("/debug-session", async (req, res) => {
  const session = await getServerSession(req);
  res.json({
    session,
    timestamp: new Date().toISOString(),
  });
});
