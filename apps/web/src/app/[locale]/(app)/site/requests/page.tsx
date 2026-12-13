import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { SiteRequestsManager } from "@/features/site-requests/components/site-requests-manager";

export const instant = false;

export default function SiteRequestsPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="planning.site_request.view">
        <SiteRequestsManager />
      </RequirePermission>
    </Suspense>
  );
}
