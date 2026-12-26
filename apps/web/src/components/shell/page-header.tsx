import type { ReactNode } from "react";
import { Breadcrumbs, type BreadcrumbItem } from "./breadcrumbs";

type PageHeaderProps = {
  title: string;
  subtitle?: string;
  /** Record/project code shown next to the title (monospaced, LTR-isolated). */
  code?: string;
  /** Period / "as of" context shown under the title. */
  period?: string;
  /** Optional status badge node shown next to the title. */
  status?: ReactNode;
  action?: ReactNode;
  actions?: ReactNode;
  breadcrumbs?: BreadcrumbItem[];
};

export function PageHeader({
  title,
  subtitle,
  code,
  period,
  status,
  action,
  actions,
  breadcrumbs,
}: PageHeaderProps) {
  const trailing = action ?? actions;
  return (
    <div className="flex flex-col gap-2">
      {breadcrumbs && breadcrumbs.length > 0 ? (
        <Breadcrumbs items={breadcrumbs} />
      ) : null}
      <div className="flex flex-wrap items-end gap-4">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2.5">
            <h1 className="page-title">{title}</h1>
            {code ? (
              <span className="num rounded-sm bg-sand-200 px-2 py-0.5 text-caption font-semibold text-ink-700">
                {code}
              </span>
            ) : null}
            {status}
          </div>
          {subtitle && <p className="mt-1 text-caption text-muted-foreground">{subtitle}</p>}
          {period ? (
            <p className="mt-0.5 text-caption text-muted-foreground">{period}</p>
          ) : null}
        </div>
        {trailing && (
          <div className="ms-auto flex flex-wrap items-center gap-2">{trailing}</div>
        )}
      </div>
    </div>
  );
}
