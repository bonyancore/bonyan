import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { RequirePermission } from "@/features/auth/guard";
import { RfqsManager } from "@/features/rfqs/components/rfqs-manager";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("rfqs");
  return { title: t("title") };
}

export default function RfqsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="procurement.rfq.view">
        <RfqsManager />
      </RequirePermission>
    </Suspense>
  );
}
