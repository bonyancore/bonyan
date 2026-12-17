export const instant = false;
import { Suspense } from "react";
import { TenantsConsole } from "@/features/operator/tenants-console";

export default function OperatorTenantsPage() {
  return (
    <Suspense>
      <TenantsConsole />
    </Suspense>
  );
}
