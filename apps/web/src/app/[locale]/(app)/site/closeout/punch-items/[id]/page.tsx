import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { PunchItemDetailView } from "@/features/closeout/components/punch-item-detail";

export const instant = false;

export default async function PunchItemDetailPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="closeout.punch_item.view">
        <PunchItemDetailView id={id} />
      </RequirePermission>
    </Suspense>
  );
}
