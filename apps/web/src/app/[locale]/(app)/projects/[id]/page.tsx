import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { ProjectDetails } from "@/features/projects/components/project-details";

export const instant = false;

export default async function ProjectDetailsPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="core.project.view">
        <ProjectDetails projectId={id} />
      </RequirePermission>
    </Suspense>
  );
}
