import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { RequirePermission } from "@/features/auth/guard";
import { PartiesView } from "@/features/master-data/components/parties-view";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("masterDataParties");
  return { title: t("title") };
}

export default function PartiesPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="core.party.view">
        <PartiesView />
      </RequirePermission>
    </Suspense>
  );
}
