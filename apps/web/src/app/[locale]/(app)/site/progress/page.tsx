import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { RequirePermission } from "@/features/auth/guard";
import { ProgressEntriesView } from "@/features/progress-entries/components/progress-entries-view";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("progressEntries");
  return { title: t("title") };
}

export default function ProgressPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="planning.progress.view">
        <ProgressEntriesView />
      </RequirePermission>
    </Suspense>
  );
}
