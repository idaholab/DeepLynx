// server/routes/oauth.ts
//
// Express port of src/app/api/oauth/authorize/route.ts. Same auth check,
// query-param forwarding, manual-redirect relay, and error handling — only
// the session source changes (getServerSession(req) instead of Next's
// auth()).
import { Router } from "express";
import { getServerSession } from "../auth.express";
import { backendApiUrl } from "../lib/backendApiUrl";

export const oauthRouter = Router();

oauthRouter.get("/oauth/authorize", async (req, res) => {
  try {
    const session = await getServerSession(req);

    if (!session || !(session as any).tokens?.access_token) {
      const search = req.originalUrl.includes("?")
        ? req.originalUrl.slice(req.originalUrl.indexOf("?"))
        : "";
      const returnUrl = `/api/oauth/authorize${search}`;
      const frontendUrl =
        process.env.NEXTAUTH_URL || `${req.protocol}://${req.get("host")}`;
      const loginUrl = new URL("/login/signin", frontendUrl);
      loginUrl.searchParams.set("returnUrl", returnUrl);
      return res.redirect(loginUrl.toString());
    }

    const targetUrl = new URL(backendApiUrl("/oauth/authorize"));
    for (const [key, value] of Object.entries(req.query)) {
      if (typeof value === "string") {
        targetUrl.searchParams.set(key, value);
      }
    }

    const backendResponse = await fetch(targetUrl.toString(), {
      method: "GET",
      headers: {
        Authorization: `Bearer ${(session as any).tokens.access_token}`,
        "Content-Type": "application/json",
      },
      redirect: "manual",
    });

    if (backendResponse.status >= 300 && backendResponse.status < 400) {
      const location = backendResponse.headers.get("Location");
      if (location) {
        return res.redirect(302, location);
      }
    }

    if (!backendResponse.ok) {
      const errorBody = await backendResponse.text();
      console.error(
        `C# backend returned error: ${backendResponse.status} - ${errorBody}`,
      );

      try {
        const errorJson = JSON.parse(errorBody);
        return res.status(backendResponse.status).json(errorJson);
      } catch {
        return res.status(backendResponse.status).json({
          error: "server_error",
          error_description: "Backend request failed",
        });
      }
    }

    const responseBody = await backendResponse.text();
    res.status(backendResponse.status);
    res.set(
      "Content-Type",
      backendResponse.headers.get("Content-Type") || "application/json",
    );
    return res.send(responseBody);
  } catch (error) {
    console.error("Error in OAuth authorize proxy:", error);
    return res.status(500).json({
      error: "server_error",
      error_description: "An unexpected error occurred in the authorization proxy",
    });
  }
});
