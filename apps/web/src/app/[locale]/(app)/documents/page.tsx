import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { RequirePermission } from "@/features/auth/guard";
import { DocumentsView } from "@/features/documents/components/documents-view";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("documents");
  return { title: t("title") };
}

export default function DocumentsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="docs.document.view">
        <DocumentsView />
      </RequirePermission>
    </Suspense>
  );
}
