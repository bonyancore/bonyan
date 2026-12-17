import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { RequirePermission } from "@/features/auth/guard";
import { CashForecastView } from "@/features/cash/components/cash-forecast-view";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("cashForecast");
  return { title: t("title") };
}

export default function CashForecastPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="cash.forecast.view">
        <CashForecastView />
      </RequirePermission>
    </Suspense>
  );
}
