import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { ReturnNoteDetail } from "@/features/return-notes/return-note-detail";

export const instant = false;
export const metadata: Metadata = { title: "Return Note" };

export default async function ReturnNoteDetailPage({ params }: PageProps<"/[locale]/procurement/return-notes/[id]">) {
  const { id } = await params;
  const t = await getTranslations("procurementHome");
  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("returnNoteDetail")}
      />
      <ReturnNoteDetail id={id} />
    </>
  );
}
