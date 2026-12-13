import { RequirePermission } from "@/features/auth/guard";
import { ProjectRegister } from "@/features/projects/components/project-register";

export const instant = false;

export default function ProjectsPage() {
  return (
    <RequirePermission permission="core.project.view">
      <ProjectRegister />
    </RequirePermission>
  );
}
