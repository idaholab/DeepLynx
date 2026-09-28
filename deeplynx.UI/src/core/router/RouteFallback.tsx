// Rendered by react-router while a route's loader (or the initial hydration
// of the router itself) is pending and no page-specific loading UI has
// mounted yet. Without a HydrateFallback on every loader-bearing route,
// react-router renders nothing at all during initial hydration — seen as a
// blank page plus a "No HydrateFallback element provided" console warning.
export default function RouteFallback() {
  return (
    <div className="flex min-h-screen items-center justify-center bg-base-100">
      <span className="loading loading-spinner loading-lg text-primary" />
    </div>
  );
}
