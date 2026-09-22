// server/authContext.ts
//
// Auth.js callbacks (jwt/redirect in auth.express.ts) don't receive the
// current request, but the ported logic — reading the `organizationSession`
// cookie during sign-in and building the post-login redirect — needs it, the
// same way auth.ts's Next version reads it via `next/headers` cookies(). This
// AsyncLocalStorage carries the current request through the ExpressAuth
// handler so those callbacks can read req.cookies without changing their
// shape or behavior.
import { AsyncLocalStorage } from "node:async_hooks";
import type { Request } from "express";

type AuthRequestContext = { req: Request };

export const authRequestContext = new AsyncLocalStorage<AuthRequestContext>();

/** Cookie reader used by the ported auth.ts callbacks (jwt/redirect). */
export function getRequestCookie(name: string): string | undefined {
  const store = authRequestContext.getStore();
  return store?.req.cookies?.[name];
}
