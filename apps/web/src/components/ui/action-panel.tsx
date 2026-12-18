import * as React from "react";
import { cn } from "@/lib/utils";

export interface ActionPanelProps extends React.HTMLAttributes<HTMLDivElement> {
  title?: string;
  description?: string;
  actions?: React.ReactNode;
}

export function ActionPanel({
  title,
  description,
  actions,
  className,
  children,
  ...props
}: ActionPanelProps) {
  return (
    <div
      className={cn(
        "rounded-lg border border-border bg-card p-4 shadow-hair",
        className,
      )}
      {...props}
    >
      {title ? <div className="text-h2 font-semibold text-foreground">{title}</div> : null}
      {description ? (
        <p className="mt-1 text-caption text-muted-foreground">{description}</p>
      ) : null}
      {children ? <div className="mt-3">{children}</div> : null}
      {actions ? <div className="mt-3 flex flex-wrap items-center gap-2">{actions}</div> : null}
    </div>
  );
}
