import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { ZonesManager } from "@/features/zones/components/zones-manager";

export const instant = false;

export default async function ProjectZonesPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="core.project.view">
        <ZonesManager projectId={id} />
      </RequirePermission>
    </Suspense>
  );
}
