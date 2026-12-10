import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { ProjectSetupWorkspace } from "@/features/projects/components/project-setup";

export const instant = false;

export default async function ProjectSetupPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="core.project.view">
        <ProjectSetupWorkspace projectId={id} />
      </RequirePermission>
    </Suspense>
  );
}
