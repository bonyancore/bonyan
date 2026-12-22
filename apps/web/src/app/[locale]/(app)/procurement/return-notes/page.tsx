import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { ReturnNotesList } from "@/features/return-notes/return-notes-list";

export const instant = false;
export const metadata: Metadata = { title: "Return Notes" };

export default async function ReturnNotesPage() {
  const t = await getTranslations("procurementHome");
  const nav = await getTranslations("nav");
  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("returnNotesTitle")}
        subtitle={t("returnNotesSubtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("returnNotesTitle") },
        ]}
      />
      <ReturnNotesList />
    </>
  );
}
