import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { RequirePermission } from "@/features/auth/guard";
import { EarnedValueView } from "@/features/earned-value/components/earned-value-view";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("earnedValue");
  return { title: t("title") };
}

export default function EarnedValuePage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="cost.budget.view">
        <EarnedValueView />
      </RequirePermission>
    </Suspense>
  );
}
