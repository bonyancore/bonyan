import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { MeasurementSheetsManager } from "@/features/contracts/components/measurement-sheets-manager";

export const instant = false;

export default async function ContractMeasurementsPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.measurement.view">
        <MeasurementSheetsManager contractId={id} />
      </RequirePermission>
    </Suspense>
  );
}