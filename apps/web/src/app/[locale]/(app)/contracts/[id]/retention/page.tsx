import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { RetentionWorkspace } from "@/features/contracts/components/retention-workspace";

export const instant = false;

export default async function ContractRetentionPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.retention.view">
        <RetentionWorkspace contractId={id} />
      </RequirePermission>
    </Suspense>
  );
}
