export default function AppSegmentLoading() {
  return (
    <div className="space-y-4" aria-busy="true" aria-live="polite">
      <div className="h-8 w-48 animate-pulse rounded bg-sand-200" />
      <div className="h-24 animate-pulse rounded-lg bg-card shadow-hair" />
      <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <div className="h-20 animate-pulse rounded-lg bg-card shadow-hair" />
        <div className="h-20 animate-pulse rounded-lg bg-card shadow-hair" />
        <div className="h-20 animate-pulse rounded-lg bg-card shadow-hair" />
        <div className="h-20 animate-pulse rounded-lg bg-card shadow-hair" />
      </div>
      <div className="h-48 animate-pulse rounded-lg bg-card shadow-hair" />
    </div>
  );
}