import { redirect } from "react-router-dom";

// Loader-side port of proxy.ts's STEP 1 (authentication) and the
// session.error branch. Org-selection gating (STEP 2) is already ported
// per-route in each adapter's own loader (e.g. HomeAdapter.tsx via
// readOrganizationId()) — this guard only covers what nothing else does:
// verifying a session exists and clearing state when Auth.js reports a
// refresh failure, before the protected route's own loader/component runs.
//
// Loaders can't use React hooks (useSafeSession), so this hits the same
// `/api/auth/session` endpoint next-auth/react's SessionProvider polls,
// mirroring auth() being called directly in the Next middleware.
const SESSION_ENDPOINT = "/api/auth/session";

type GuardSession = {
  user?: unknown;
  error?: string;
} | null;

async function fetchSession(): Promise<GuardSession> {
  try {
    const res = await fetch(SESSION_ENDPOINT, { credentials: "include" });
    if (!res.ok) return null;
    const data = await res.json();
    // next-auth's /session endpoint returns `{}` (no `user`) when signed out.
    if (!data || typeof data !== "object" || !("user" in data)) return null;
    return data as GuardSession;
  } catch {
    return null;
  }
}

// Mirrors proxy.ts's session.error branch: drop the auth + app cookies and
// send the user back to sign in with the same query flag.
function clearSessionState(): void {
  const cookiesToClear = [
    "next-auth.session-token",
    "__Secure-next-auth.session-token",
    "organizationSession",
    "projectSession",
  ];
  for (const name of cookiesToClear) {
    document.cookie = `${name}=; path=/; max-age=0`;
  }
  localStorage.removeItem("organizationSession");
  localStorage.removeItem("projectSession");
}

function isAuthDisabled(): boolean {
  return process.env.NEXT_PUBLIC_DISABLE_FRONTEND_AUTHENTICATION === "true";
}

// Attach as a loader on any route that proxy.ts protected (STEP 1). Pass the
// request's current pathname+search so the /oauth/device/verify returnUrl
// behavior (proxy.ts:82-84) carries through.
export async function requireSession({ request }: { request: Request }) {
  if (isAuthDisabled()) return null;

  const session = await fetchSession();

  if (session?.error) {
    clearSessionState();
    throw redirect("/login/signin?session_expired=true");
  }

  if (!session) {
    const url = new URL(request.url);
    const signInUrl = new URL("/login/signin", url.origin);
    if (url.pathname.startsWith("/oauth/device/verify")) {
      signInUrl.searchParams.set("returnUrl", `${url.pathname}${url.search}`);
    }
    throw redirect(`${signInUrl.pathname}${signInUrl.search}`);
  }

  return null;
}
