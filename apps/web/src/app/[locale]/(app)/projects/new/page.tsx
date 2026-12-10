import { RequirePermission } from "@/features/auth/guard";
import { CreateProjectForm } from "@/features/projects/components/create-project-form";

export default function NewProjectPage() {
  return (
    <RequirePermission permission="core.project.create">
      <CreateProjectForm />
    </RequirePermission>
  );
}
