"use client";

import { ChevronRight } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { ModuleTabs } from "@/components/shell/module-tabs";
import { Link } from "@/i18n/navigation";
import { cn } from "@/lib/utils";
import { useProjectDetails } from "../queries";

/**
 * Keeps the project identity and the section tabs visible on every project
 * screen, so the workspace never loses its context.
 */
export function ProjectNav({ projectId }: { projectId: string }) {
  const t = useTranslations("projectNav");
  const locale = useLocale();
  const query = useProjectDetails(projectId);
  const project = query.data?.data;

  const name = project
    ? locale === "ar"
      ? project.nameAr
      : project.nameEn || project.nameAr
    : null;

  const items = [
    { href: `/projects/${projectId}`, label: t("overview"), exact: true },
    { href: `/projects/${projectId}/setup`, label: t("setup") },
    { href: `/projects/${projectId}/zones`, label: t("zones") },
    { href: `/projects/${projectId}/work-packages`, label: t("workPackages") },
    { href: `/projects/${projectId}/members`, label: t("members") },
  ];

  return (
    <div className="flex flex-col gap-3">
      <nav
        aria-label={t("label")}
        className="flex flex-wrap items-center gap-2 text-caption"
      >
        <Link
          href="/projects"
          className="rounded-sm text-muted-foreground transition-colors hover:text-foreground focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
        >
          {t("projects")}
        </Link>
        <ChevronRight className="size-3.5 shrink-0 text-ink-300 rtl:rotate-180" aria-hidden />
        {project ? (
          <span className="num font-semibold text-primary">{project.code}</span>
        ) : (
          <span className="h-3.5 w-16 animate-pulse rounded bg-sand-200" aria-hidden />
        )}
        {name ? (
          <span className="min-w-0 truncate font-medium text-foreground">{name}</span>
        ) : null}
        <span className={cn("num ms-auto text-micro text-muted-foreground", !project && "invisible")}>
          {project?.contractCurrency ?? "—"}
        </span>
      </nav>
      <ModuleTabs label={t("label")} items={items} />
    </div>
  );
}
