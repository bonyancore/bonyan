import { Suspense } from "react";
import type { Metadata } from "next";
import { RequirePermission } from "@/features/auth/guard";
import { DocumentsView } from "@/features/documents/components/documents-view";

export const instant = false;
export const metadata: Metadata = { title: "Documents" };

export default function DocumentsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="docs.document.view">
        <DocumentsView />
      </RequirePermission>
    </Suspense>
  );
}
