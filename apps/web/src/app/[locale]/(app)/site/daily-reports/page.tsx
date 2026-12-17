import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { RequirePermission } from "@/features/auth/guard";
import { DailyReportsView } from "@/features/daily-reports/components/daily-reports-view";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("dailyReports");
  return { title: t("title") };
}

export default function DailyReportsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="planning.daily_report.view">
        <DailyReportsView />
      </RequirePermission>
    </Suspense>
  );
}
