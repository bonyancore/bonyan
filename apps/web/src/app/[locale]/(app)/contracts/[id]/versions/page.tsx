import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { ContractVersions } from "@/features/contracts/components/contract-versions";

export const instant = false;

export default async function ContractVersionsPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.contract.view">
        <ContractVersions id={id} />
      </RequirePermission>
    </Suspense>
  );
}