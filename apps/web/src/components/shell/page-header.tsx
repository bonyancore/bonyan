import type { ReactNode } from "react";
import { Breadcrumbs, type BreadcrumbItem } from "./breadcrumbs";

type PageHeaderProps = {
  title: string;
  subtitle?: string;
  action?: ReactNode;
  actions?: ReactNode;
  breadcrumbs?: BreadcrumbItem[];
};

export function PageHeader({ title, subtitle, action, actions, breadcrumbs }: PageHeaderProps) {
  const trailing = action ?? actions;
  return (
    <div className="flex flex-col gap-2">
      {breadcrumbs && breadcrumbs.length > 0 ? (
        <Breadcrumbs items={breadcrumbs} />
      ) : null}
      <div className="flex flex-wrap items-end gap-4">
        <div>
          <h1 className="page-title">{title}</h1>
          {subtitle && <p className="mt-1 text-caption text-muted-foreground">{subtitle}</p>}
        </div>
        {trailing && (
          <div className="ms-auto flex flex-wrap items-center gap-2">{trailing}</div>
        )}
      </div>
    </div>
  );
}
