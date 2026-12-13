import type { ReactNode } from "react";
import { ProjectNav } from "@/features/projects/components/project-nav";

export const instant = false;

export default async function ProjectWorkspaceLayout({
  children,
  params,
}: {
  children: ReactNode;
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;

  return (
    <>
      <ProjectNav projectId={id} />
      {children}
    </>
  );
}
