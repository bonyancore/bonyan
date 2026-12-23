import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { MeasurementSheetDetail } from "@/features/contracts/components/measurement-sheet-detail";

export const instant = false;

export default async function MeasurementSheetDetailPage({ params }: { params: Promise<{ id: string; sheetId: string }> }) {
  const { id, sheetId } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="contracts.measurement.view">
        <MeasurementSheetDetail contractId={id} sheetId={sheetId} />
      </RequirePermission>
    </Suspense>
  );
}