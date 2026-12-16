import { Suspense } from "react";
import type { Metadata } from "next";
import { RequirePermission } from "@/features/auth/guard";
import { ScheduleView } from "@/features/schedule/components/schedule-view";

export const instant = false;
export const metadata: Metadata = { title: "Schedule & Baselines" };

export default function SchedulePage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="planning.schedule.view">
        <ScheduleView />
      </RequirePermission>
    </Suspense>
  );
}
