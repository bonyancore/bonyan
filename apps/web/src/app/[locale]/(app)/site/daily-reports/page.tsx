import { Suspense } from "react";
import type { Metadata } from "next";
import { RequirePermission } from "@/features/auth/guard";
import { DailyReportsView } from "@/features/daily-reports/components/daily-reports-view";

export const instant = false;
export const metadata: Metadata = { title: "Daily Site Reports" };

export default function DailyReportsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="planning.daily_report.view">
        <DailyReportsView />
      </RequirePermission>
    </Suspense>
  );
}
