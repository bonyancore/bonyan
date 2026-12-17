import { Suspense } from "react";
import type { Metadata } from "next";
import { RequirePermission } from "@/features/auth/guard";
import { ProgressEntriesView } from "@/features/progress-entries/components/progress-entries-view";

export const instant = false;
export const metadata: Metadata = { title: "Progress & Verification" };

export default function ProgressPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="planning.progress.view">
        <ProgressEntriesView />
      </RequirePermission>
    </Suspense>
  );
}
