import { RequirePermission } from "@/features/auth/guard";
import { UnitsCatalogue } from "@/features/units/components/units-catalogue";

export const instant = false;

export default function UnitsPage() {
  return (
    <RequirePermission permission="core.unit.view">
      <UnitsCatalogue />
    </RequirePermission>
  );
}