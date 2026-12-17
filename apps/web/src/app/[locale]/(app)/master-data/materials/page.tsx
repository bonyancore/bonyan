import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { RequirePermission } from "@/features/auth/guard";
import { MaterialsView } from "@/features/master-data/components/materials-view";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("masterDataMaterials");
  return { title: t("title") };
}

export default function MaterialsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="core.material.view">
        <MaterialsView />
      </RequirePermission>
    </Suspense>
  );
}
