import * as React from "react";
import { cn } from "@/lib/utils";

export interface WorkspaceHeaderProps {
  company?: string;
  projectName?: string;
  projectCode?: string;
  projectStatus?: string;
  switcher?: React.ReactNode;
  actions?: React.ReactNode;
  className?: string;
}

export function WorkspaceHeader({
  company,
  projectName,
  projectCode,
  projectStatus,
  switcher,
  actions,
  className,
}: WorkspaceHeaderProps) {
  return (
    <div
      className={cn(
        "flex flex-wrap items-center justify-between gap-3 rounded-lg bg-card px-4 py-3 shadow-hair",
        className,
      )}
    >
      <div className="flex min-w-0 items-center gap-3">
        {company ? (
          <span className="text-caption font-medium text-muted-foreground">{company}</span>
        ) : null}
        {projectName ? (
          <div className="min-w-0">
            <div className="flex items-center gap-2">
              <span className="truncate text-h2 font-semibold text-foreground">
                {projectName}
              </span>
              {projectCode ? (
                <span className="num text-caption text-muted-foreground">{projectCode}</span>
              ) : null}
              {projectStatus ? (
                <span className="rounded-md bg-sand-200 px-2 py-0.5 text-caption text-ink-700">
                  {projectStatus}
                </span>
              ) : null}
            </div>
          </div>
        ) : null}
        {switcher ? <div className="ms-2">{switcher}</div> : null}
      </div>
      {actions ? <div className="flex items-center gap-2">{actions}</div> : null}
    </div>
  );
}
