import { Suspense } from "react";
import type { Metadata } from "next";
import { RequirePermission } from "@/features/auth/guard";
import { EarnedValueView } from "@/features/earned-value/components/earned-value-view";

export const instant = false;
export const metadata: Metadata = { title: "Earned Value" };

export default function EarnedValuePage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="cost.budget.view">
        <EarnedValueView />
      </RequirePermission>
    </Suspense>
  );
}
