import { Suspense } from "react";
import type { Metadata } from "next";
import { RequirePermission } from "@/features/auth/guard";
import { PartiesView } from "@/features/master-data/components/parties-view";

export const instant = false;
export const metadata: Metadata = { title: "Parties" };

export default function PartiesPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="core.party.view">
        <PartiesView />
      </RequirePermission>
    </Suspense>
  );
}
