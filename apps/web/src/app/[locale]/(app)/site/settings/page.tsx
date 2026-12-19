import { Suspense } from "react";
import type { Metadata } from "next";
import { RequirePermission } from "@/features/auth/guard";
import { PlanningSettingsView } from "@/features/planning-settings/components/planning-settings-view";

export const instant = false;
export const metadata: Metadata = { title: "Planning Settings" };

export default function PlanningSettingsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="planning.schedule.view">
        <PlanningSettingsView />
      </RequirePermission>
    </Suspense>
  );
}
