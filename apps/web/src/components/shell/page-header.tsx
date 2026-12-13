import type { ReactNode } from "react";

type PageHeaderProps = {
  title: string;
  subtitle?: string;
  action?: ReactNode;
  actions?: ReactNode;
};

export function PageHeader({ title, subtitle, action, actions }: PageHeaderProps) {
  const trailing = action ?? actions;
  return (
    <div className="flex flex-wrap items-end gap-4">
      <div>
        <h1 className="page-title">{title}</h1>
        {subtitle && <p className="mt-1 text-caption text-muted-foreground">{subtitle}</p>}
      </div>
      {trailing && (
        <div className="ms-auto flex flex-wrap items-center gap-2">{trailing}</div>
      )}
    </div>
  );
}
