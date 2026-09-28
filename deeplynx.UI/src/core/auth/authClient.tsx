// src/app/lib/auth/authClient.ts
//
// The client-side auth seam. Per the migration plan, every session/token read
// or auth action should go through this module (plus useSafeSession.ts and
// client_service/api.ts, which already talk to next-auth/react directly) —
// not next-auth/react itself. That keeps a later swap of the auth library
// (e.g. to okta-react) to a small, known set of files.
"use client";

import { SessionProvider, signIn, signOut } from "next-auth/react";
import type { ReactNode } from "react";
import { useSafeSession } from "@/core/auth/useSafeSession";

export function AuthProvider({ children }: { children: ReactNode }) {
  // Always render SessionProvider to avoid hook errors — same as the
  // ClientProviders.tsx behavior this replaces.
  return (
    <SessionProvider refetchOnWindowFocus={false}>{children}</SessionProvider>
  );
}

export async function signInOkta(callbackUrl: string): Promise<void> {
  await signIn("okta", { callbackUrl, redirect: true });
}

export async function signOutTo(callbackUrl: string): Promise<void> {
  await signOut({ callbackUrl, redirect: true });
}

export const useAuthSession = useSafeSession;
