"use client";

import { useState } from "react";
import Link from "next/link";
import { useLocale, useTranslations } from "next-intl";
import { Building2, Plus, RefreshCw, Search } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { StatusChip } from "@/components/ui/status-chip";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useProjectsList } from "../queries";
import { projectStatusTone } from "../status";

const PROJECT_STATUSES = [
  "",
  "DRAFT",
  "SETUP",
  "ACTIVE",
  "ON_HOLD",
  "CLOSING",
  "CLOSED",
  "CANCELLED",
] as const;

export function ProjectRegister() {
  const locale = useLocale();
  const isAr = locale === "ar";
  const t = useTranslations("projectRegister");
  const nav = useTranslations("nav");
  const tStatus = useTranslations("projectStatus");
  const { can } = useAuth();
  const canCreate = can("core.project.create");

  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<string>("");
  const [cursor, setCursor] = useState<string | undefined>(undefined);

  const query = useProjectsList({
    q: search.trim() || undefined,
    status: status || undefined,
    cursor,
    limit: 20,
  });

  const items = query.data?.data?.items ?? [];
  const nextCursor = query.data?.data?.nextCursor ?? null;

  return (
    <div className="space-y-6">
      <PageHeader
        title={t("title")}
        breadcrumbs={[{ label: nav("home"), href: "/dashboard" }, { label: t("title") }]}
        subtitle={
          isAr
            ? "إدارة المشاريع الإنشائية، الإعداد، والنطاقات وحزم العمل"
            : "Manage construction projects, setup readiness, zones, and work packages"
        }
        actions={
          canCreate ? (
            <Link href={`/${locale}/projects/new`}>
              <Button className="gap-2">
                <Plus className="h-4 w-4" />
                {t("newProject")}
              </Button>
            </Link>
          ) : null
        }
      />

      <Card className="p-4">
        <div className="flex flex-wrap items-center gap-3">
          <div className="relative flex-1 min-w-[220px]">
            <Search className="pointer-events-none absolute start-3 top-1/2 h-4 w-4 -translate-y-1/2 text-[var(--ink-3)]" />
            <input
              type="search"
              value={search}
              onChange={(e) => {
                setSearch(e.target.value);
                setCursor(undefined);
              }}
              placeholder={
                t("searchPlaceholder")
              }
              className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] ps-9 pe-3 text-sm text-[var(--ink)] outline-none focus:border-[var(--brand)]"
            />
          </div>

          <select
            value={status}
            onChange={(e) => {
              setStatus(e.target.value);
              setCursor(undefined);
            }}
            aria-label={t("filterStatus")}
            className="h-10 rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 text-sm text-[var(--ink)] outline-none focus:border-[var(--brand)]"
          >
            {PROJECT_STATUSES.map((s) => (
              <option key={s || "all"} value={s}>
                {s || t("allStatuses")}
              </option>
            ))}
          </select>

          <Button
            variant="outline"
            size="sm"
            onClick={() => query.refetch()}
            disabled={query.isFetching}
            className="gap-2"
          >
            <RefreshCw className={`h-4 w-4 ${query.isFetching ? "animate-spin" : ""}`} />
            {t("refresh")}
          </Button>
        </div>
      </Card>

      {query.isLoading ? (
        <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
          {Array.from({ length: 6 }).map((_, idx) => (
            <Card key={idx} className="h-36 animate-pulse bg-[var(--surface)] p-5" />
          ))}
        </div>
      ) : query.isError ? (
        <Card className="p-8 text-center">
          <p className="text-sm font-medium text-[var(--danger)]">
            {query.error instanceof Error
              ? query.error.message
              : isAr
                ? "تعذر تحميل المشاريع"
                : "Failed to load projects"}
          </p>
          <Button variant="outline" className="mt-4" onClick={() => query.refetch()}>
            {t("retry")}
          </Button>
        </Card>
      ) : items.length === 0 ? (
        <Card className="p-10 text-center">
          <Building2 className="mx-auto h-10 w-10 text-[var(--ink-3)]" />
          <h3 className="mt-3 text-base font-semibold text-[var(--ink)]">
            {t("noMatching")}
          </h3>
          <p className="mt-1 text-sm text-[var(--ink-2)]">
            {isAr
              ? "ابدأ بإنشاء مشروع جديد أو عدّل معايير البحث."
              : "Create a new project or adjust your search filters."}
          </p>
          {canCreate ? (
            <Link href={`/${locale}/projects/new`} className="mt-4 inline-block">
              <Button>{t("createProject")}</Button>
            </Link>
          ) : null}
        </Card>
      ) : (
        <>
          <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
            {items.map((project) => (
              <Link
                key={project.id}
                href={`/${locale}/projects/${project.id}`}
                className="block transition-transform hover:-translate-y-0.5"
              >
                <Card className="flex h-full flex-col justify-between p-5 transition-shadow hover:shadow-hover">
                  <div>
                    <div className="flex items-start justify-between gap-2">
                      <span className="font-mono text-xs font-semibold text-[var(--brand)]">
                        {project.code}
                      </span>
                      <StatusChip tone={projectStatusTone(project.status)}>
                        {tStatus.has(project.status as never)
                          ? tStatus(project.status as never)
                          : project.status}
                      </StatusChip>
                    </div>
                    <h3 className="mt-2 text-base font-semibold text-[var(--ink)]">
                      {isAr ? project.nameAr : project.nameEn || project.nameAr}
                    </h3>
                    <p className="mt-1 text-xs text-[var(--ink-2)]">
                      {project.projectType} · {project.contractCurrency}
                    </p>
                  </div>
                  <div className="mt-4 flex items-center justify-between border-t border-[var(--line)] pt-3 text-xs text-[var(--ink-3)]">
                    <span>{project.plannedStartDate ?? "—"}</span>
                    <span>{project.plannedEndDate ?? "—"}</span>
                  </div>
                </Card>
              </Link>
            ))}
          </div>

          {nextCursor ? (
            <div className="flex justify-center">
              <Button variant="outline" onClick={() => setCursor(nextCursor)}>
                {t("loadMore")}
              </Button>
            </div>
          ) : null}
        </>
      )}
    </div>
  );
}
