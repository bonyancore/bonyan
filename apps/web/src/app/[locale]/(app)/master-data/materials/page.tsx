import { Suspense } from "react";
import type { Metadata } from "next";
import { RequirePermission } from "@/features/auth/guard";
import { MaterialsView } from "@/features/master-data/components/materials-view";

export const instant = false;
export const metadata: Metadata = { title: "Materials" };

export default function MaterialsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="core.material.view">
        <MaterialsView />
      </RequirePermission>
    </Suspense>
  );
}
