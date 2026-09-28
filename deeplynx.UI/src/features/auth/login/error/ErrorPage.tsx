// src/features/auth/login/error/ErrorPage.tsx
//
// authConfig.pages.error (server/auth.express.ts) points here. No custom
// page ever existed for this path (in the old Next app either), so a failed
// sign-in previously landed on a bare 404 with no indication of what went
// wrong.
"use client";
import Image from "next/image";
import Link from "next/link";
import { useSearchParams } from "next/navigation";

const ERROR_MESSAGES: Record<string, string> = {
  Configuration:
    "There is a problem with the server configuration. Check that the server is configured correctly.",
  AccessDenied: "You do not have permission to sign in.",
  Verification:
    "The sign in link is no longer valid. It may have been used already or it may have expired.",
};

const DEFAULT_MESSAGE = "An unexpected error occurred while signing in.";

export default function LoginError() {
  const searchParams = useSearchParams();
  const error = searchParams.get("error");
  const message = (error && ERROR_MESSAGES[error]) || DEFAULT_MESSAGE;

  return (
    <div className="flex flex-col items-center justify-center app-header min-h-screen gap-4 sm:p-22 font-[family-name:var(--font-roboto-sans)]">
      <div className="flex flex-col items-center sm:items-start mb-0">
        <Image
          src="/assets/nexusWhite.png"
          alt="DeepLynx logo"
          width={265.8}
          height={113.9}
          priority
        />
      </div>
      <main className="flex flex-col items-center w-full max-w-lg">
        <div className="w-full bg-white rounded-2xl shadow-2xl overflow-hidden p-6 text-center">
          <h2 className="text-2xl font-bold text-gray-800 mb-4">
            Sign in failed
          </h2>
          <p className="text-gray-700 mb-6 text-sm">{message}</p>
          {error && (
            <p className="text-gray-400 mb-6 text-xs">Error code: {error}</p>
          )}
          <Link
            href="/login/signin"
            className="inline-block w-full py-4 text-sm text-center text-gray-50 bg-gray-700 border-2 border-black rounded-xl hover:bg-gray-600 transition-colors"
          >
            Back to sign in
          </Link>
        </div>
      </main>
    </div>
  );
}
