import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { ContractDetail } from "@/features/contracts/components/contract-detail";

export const instant = false;

export default async function ContractDetailPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.contract.view">
        <ContractDetail id={id} />
      </RequirePermission>
    </Suspense>
  );
}