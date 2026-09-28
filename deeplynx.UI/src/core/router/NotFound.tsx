import Link from "next/link";

// No error.tsx/not-found.tsx existed in the Next app (Phase 0 inventory) — this
// is net-new, required by Phase 4's "add a compatible 404 route" requirement.
// Styled to match the existing unauthorized/page.tsx pattern for consistency.
export default function NotFound() {
  return (
    <main className="flex min-h-[60vh] items-center justify-center px-6">
      <section className="max-w-md text-center">
        <h1 className="text-2xl font-semibold">Page not found</h1>
        <p className="mt-3 text-base-content/70">
          The page you&apos;re looking for doesn&apos;t exist.
        </p>
        <Link href="/" className="btn btn-primary mt-6">
          Return home
        </Link>
      </section>
    </main>
  );
}
