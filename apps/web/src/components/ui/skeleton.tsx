import * as React from "react";
import { cn } from "@/lib/utils";

export interface SkeletonProps extends React.HTMLAttributes<HTMLDivElement> {
  circle?: boolean;
}

export function Skeleton({ className, circle = false, ...props }: SkeletonProps) {
  return (
    <div
      aria-hidden
      className={cn(
        "sk-shimmer",
        circle ? "rounded-full" : "rounded-sm",
        className,
      )}
      {...props}
    />
  );
}

export function SkeletonText({
  lines = 3,
  className,
}: {
  lines?: number;
  className?: string;
}) {
  return (
    <div className={cn("space-y-2", className)}>
      {Array.from({ length: lines }).map((_, i) => (
        <Skeleton
          key={i}
          className={cn("h-3.5", i === lines - 1 ? "w-2/3" : "w-full")}
        />
      ))}
    </div>
  );
}

export function DelayedSkeleton({
  delayMs = 300,
  children,
}: {
  delayMs?: number;
  children: React.ReactNode;
}) {
  const [visible, setVisible] = React.useState(delayMs <= 0);

  React.useEffect(() => {
    if (delayMs <= 0) {
      return;
    }
    const timer = window.setTimeout(() => setVisible(true), delayMs);
    return () => window.clearTimeout(timer);
  }, [delayMs]);

  if (!visible) {
    return null;
  }

  return <div aria-busy="true">{children}</div>;
}

export function HomeSkeleton() {
  return (
    <div aria-busy="true" className="flex flex-col gap-6">
      <div className="grid gap-4 lg:grid-cols-3">
        <div className="flex flex-col gap-3 rounded-lg bg-card p-5 shadow-hair lg:col-span-2">
          <Skeleton className="h-4 w-36" />
          {[0, 1, 2].map((idx) => (
            <div key={idx} className="flex items-center gap-3 border-t py-3 first:border-t-0">
              <Skeleton className="h-8 w-8 shrink-0" />
              <div className="flex-1 space-y-2">
                <Skeleton className="h-4 w-3/5" />
                <Skeleton className="h-3 w-2/5" />
              </div>
              <Skeleton className="h-8 w-24" />
            </div>
          ))}
        </div>
        <div className="flex flex-col gap-3 rounded-lg bg-card p-5 shadow-hair">
          <Skeleton className="h-4 w-28" />
          <SkeletonText lines={4} />
        </div>
      </div>
    </div>
  );
}

export function BoardSkeleton({ columns = 4 }: { columns?: number }) {
  return (
    <div
      aria-busy="true"
      className="grid gap-4"
      style={{ gridTemplateColumns: `repeat(${columns}, minmax(220px, 1fr))` }}
    >
      {Array.from({ length: columns }).map((_, col) => (
        <div key={col} className="flex flex-col gap-3">
          <div className="flex items-center justify-between border-b-2 border-ink-900 pb-2">
            <Skeleton className="h-4 w-24" />
            <Skeleton className="h-5 w-8" />
          </div>
          {[0, 1, 2].map((card) => (
            <div key={card} className="flex flex-col gap-2.5 rounded-md bg-card p-3.5 shadow-hair">
              <Skeleton className="h-3 w-16" />
              <Skeleton className="h-4 w-5/6" />
              <Skeleton className="h-2 w-full" />
              <div className="flex items-center justify-between">
                <Skeleton className="h-6 w-6" />
                <Skeleton className="h-5 w-16" />
              </div>
            </div>
          ))}
        </div>
      ))}
    </div>
  );
}

export function RegisterSkeleton({ rows = 6 }: { rows?: number }) {
  return (
    <div aria-busy="true" className="flex flex-col gap-4">
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        {[0, 1, 2, 3].map((tile) => (
          <div key={tile} className="space-y-2 rounded-lg bg-card p-4 shadow-hair">
            <Skeleton className="h-3 w-24" />
            <Skeleton className="h-7 w-28" />
            <Skeleton className="h-3 w-36" />
          </div>
        ))}
      </div>
      <div className="overflow-hidden rounded-lg bg-card shadow-hair">
        <div className="flex items-center gap-4 border-b-2 border-ink-900 px-4 py-3">
          <Skeleton className="h-3.5 w-20" />
          <Skeleton className="h-3.5 w-40" />
          <Skeleton className="ms-auto h-3.5 w-20" />
        </div>
        {Array.from({ length: rows }).map((_, row) => (
          <div key={row} className="flex items-center gap-4 border-b px-4 py-3.5 last:border-b-0">
            <Skeleton className="h-4 w-20" />
            <Skeleton className="h-4 w-52" />
            <Skeleton className="h-5 w-16" />
            <Skeleton className="ms-auto h-4 w-24" />
          </div>
        ))}
      </div>
    </div>
  );
}

export function RecordSkeleton() {
  return (
    <div aria-busy="true" className="flex flex-col gap-4">
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        {[0, 1, 2, 3].map((tile) => (
          <div key={tile} className="space-y-2 rounded-lg bg-card p-4 shadow-hair">
            <Skeleton className="h-3 w-20" />
            <Skeleton className="h-7 w-24" />
          </div>
        ))}
      </div>
      <div className="grid gap-4 lg:grid-cols-3">
        <div className="space-y-4 rounded-lg bg-card p-5 shadow-hair lg:col-span-2">
          <Skeleton className="h-5 w-40" />
          <SkeletonText lines={5} />
        </div>
        <div className="space-y-3 rounded-lg bg-card p-5 shadow-hair">
          <Skeleton className="h-5 w-28" />
          <SkeletonText lines={3} />
        </div>
      </div>
    </div>
  );
}

export function FormSkeleton() {
  return (
    <div aria-busy="true" className="grid gap-5 lg:grid-cols-3">
      <div className="space-y-4 rounded-lg bg-card p-6 shadow-hair lg:col-span-2">
        <Skeleton className="h-5 w-40" />
        <div className="grid gap-4 sm:grid-cols-2">
          {[0, 1, 2, 3].map((field) => (
            <div key={field} className="space-y-2">
              <Skeleton className="h-3.5 w-24" />
              <Skeleton className="h-11 w-full" />
            </div>
          ))}
        </div>
      </div>
      <div className="space-y-3 rounded-lg bg-card p-5 shadow-hair">
        <Skeleton className="h-5 w-28" />
        <SkeletonText lines={4} />
      </div>
    </div>
  );
}
