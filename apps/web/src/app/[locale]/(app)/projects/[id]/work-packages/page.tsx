import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { WorkPackagesManager } from "@/features/work-packages/components/work-packages-manager";

export const instant = false;

export default async function ProjectWorkPackagesPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="core.project.view">
        <WorkPackagesManager projectId={id} />
      </RequirePermission>
    </Suspense>
  );
}
