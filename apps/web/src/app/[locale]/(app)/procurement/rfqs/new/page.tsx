import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { RequirePermission } from "@/features/auth/guard";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { RfqCreateForm } from "@/features/rfqs/components/rfq-create-form";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("rfqs");
  return { title: t("createTitle") };
}

export default async function NewRfqPage({
  searchParams,
}: {
  searchParams: Promise<{ purchaseRequestId?: string }>;
}) {
  const { purchaseRequestId } = await searchParams;
  const t = await getTranslations("rfqs");

  return (
    <>
      <ProcurementNav />
      <PageHeader title={t("createTitle")} subtitle={t("createSubtitle")} />
      <Suspense fallback={null}>
        <RequirePermission permission="procurement.rfq.create">
          <RfqCreateForm initialPurchaseRequestId={purchaseRequestId ?? ""} />
        </RequirePermission>
      </Suspense>
    </>
  );
}
