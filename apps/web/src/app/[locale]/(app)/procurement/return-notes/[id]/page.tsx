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
  const nav = await getTranslations("nav");
  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("returnNoteDetail")}
        subtitle={id}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("returnNotesTitle"), href: "/procurement/return-notes" },
          { label: id },
        ]}
      />
      <ReturnNoteDetail id={id} />
    </>
  );
}
