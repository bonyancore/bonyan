import { Suspense } from "react";
import type { Metadata } from "next";
import { RequirePermission } from "@/features/auth/guard";
import { CashForecastView } from "@/features/cash/components/cash-forecast-view";

export const instant = false;
export const metadata: Metadata = { title: "Cash Forecast" };

export default function CashForecastPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="cash.forecast.view">
        <CashForecastView />
      </RequirePermission>
    </Suspense>
  );
}
