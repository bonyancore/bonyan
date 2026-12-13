import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { CreateProjectForm } from "@/features/projects/components/create-project-form";

export const instant = false;

export default function NewProjectPage() {
  return (
    <Suspense fallback={null}>
      <RequirePermission permission="core.project.create">
        <CreateProjectForm />
      </RequirePermission>
    </Suspense>
  );
}
