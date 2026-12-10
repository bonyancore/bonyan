import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { ProjectMembersManager } from "@/features/project-members/components/project-members-manager";

export const instant = false;

export default async function ProjectMembersPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="core.project.view">
        <ProjectMembersManager projectId={id} />
      </RequirePermission>
    </Suspense>
  );
}
