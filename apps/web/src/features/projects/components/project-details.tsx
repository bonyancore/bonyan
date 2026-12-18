"use client";

import { useState } from "react";
import Link from "next/link";
import { useLocale, useTranslations } from "next-intl";
import { ArrowRight, CheckCircle2, Layers, Package, Settings2, Users } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { projectStatusTone } from "../status";
import { useProjectDetails } from "../queries";
import { useProjectLifecycle, useUpdateProject } from "../mutations";

export function ProjectDetails({ projectId }: { projectId: string }) {
  const locale = useLocale();
  const isAr = locale === "ar";
  const t = useTranslations("projectDetails");
  const nav = useTranslations("nav");
  const tStatus = useTranslations("projectStatus");
  const { can } = useAuth();
  const canManage = can("core.project.manage");

  const query = useProjectDetails(projectId);
  const updateMutation = useUpdateProject(projectId);
  const lifecycle = useProjectLifecycle(projectId);

  const project = query.data?.data;
  const etag = query.data?.etag;

  const [isEditing, setIsEditing] = useState(false);
  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");

  if (query.isLoading) {
    return (
      <div className="space-y-4">
        <Card className="h-24 animate-pulse" />
        <Card className="h-48 animate-pulse" />
      </div>
    );
  }

  if (query.isError || !project) {
    return (
      <>
        <Card className="p-8 text-center">
          <p className="text-ui text-danger-700">
            {query.error instanceof Error
              ? query.error.message
              : isAr
                ? "تعذر تحميل بيانات المشروع"
                : "Failed to load project details"}
          </p>
          <Button variant="outline" className="mt-4" onClick={() => query.refetch()}>
            {t("retry")}
          </Button>
        </Card>
      </>
    );
  }

  const statusLabel = tStatus.has(project.status as never)
    ? tStatus(project.status as never)
    : project.status;

  const startEdit = () => {
    setNameAr(project.nameAr);
    setNameEn(project.nameEn ?? "");
    setIsEditing(true);
  };

  const handleSave = async () => {
    if (!etag) return;
    await updateMutation.mutateAsync({
      ifMatch: etag,
      body: {
        nameAr: nameAr.trim(),
        nameEn: nameEn.trim() || null,
      },
    });
    setIsEditing(false);
  };

  return (
    <div className="space-y-6">
      <PageHeader
        title={isAr ? project.nameAr : project.nameEn || project.nameAr}
        subtitle={`${project.code} · ${project.projectType} · ${project.contractCurrency}`}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("projects"), href: "/projects" },
          { label: isAr ? project.nameAr : project.nameEn || project.nameAr },
        ]}
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <StatusChip tone={projectStatusTone(project.status)}>{statusLabel}</StatusChip>
            {canManage && project.status === "DRAFT" ? (
              <Button
                size="sm"
                onClick={() => lifecycle.startSetup.mutate()}
                disabled={lifecycle.startSetup.isPending}
              >
                {t("startSetup")}
              </Button>
            ) : null}
            {canManage && !isEditing && project.status !== "CLOSED" && project.status !== "CANCELLED" ? (
              <Button size="sm" variant="outline" onClick={startEdit}>
                {t("edit")}
              </Button>
            ) : null}
          </div>
        }
      />

      {isEditing ? (
        <Card className="p-5 space-y-4">
          <div className="grid gap-4 md:grid-cols-2">
            <Field id="project-name-ar" label={t("nameArabic")} required>
              <Input
                id="project-name-ar"
                value={nameAr}
                onChange={(e) => setNameAr(e.target.value)}
              />
            </Field>
            <Field id="project-name-en" label={t("nameEnglish")}>
              <Input
                id="project-name-en"
                value={nameEn}
                onChange={(e) => setNameEn(e.target.value)}
              />
            </Field>
          </div>
          <div className="flex justify-end gap-2">
            <Button variant="outline" size="sm" onClick={() => setIsEditing(false)}>
              {t("cancel")}
            </Button>
            <Button size="sm" onClick={handleSave} disabled={updateMutation.isPending || !etag}>
              {t("save")}
            </Button>
          </div>
        </Card>
      ) : null}

      <div className="grid gap-4 md:grid-cols-2 lg:grid-cols-4">
        <Link href={`/${locale}/projects/${projectId}/setup`}>
          <Card className="p-5 transition-shadow hover:shadow-hover">
            <div className="flex items-center justify-between">
              <Settings2 className="h-5 w-5 text-primary" />
              <ArrowRight className="h-4 w-4 text-[var(--ink-3)]" />
            </div>
            <h3 className="mt-3 font-semibold text-[var(--ink)]">
              {t("setupTitle")}
            </h3>
            <p className="mt-1 text-xs text-[var(--ink-2)]">
              {t("setupSubtitle")}
            </p>
          </Card>
        </Link>

        <Link href={`/${locale}/projects/${projectId}/zones`}>
          <Card className="p-5 transition-shadow hover:shadow-hover">
            <div className="flex items-center justify-between">
              <Layers className="h-5 w-5 text-primary" />
              <ArrowRight className="h-4 w-4 text-[var(--ink-3)]" />
            </div>
            <h3 className="mt-3 font-semibold text-[var(--ink)]">
              {t("zonesTitle")}
            </h3>
            <p className="mt-1 text-xs text-[var(--ink-2)]">
              {t("zonesSubtitle")}
            </p>
          </Card>
        </Link>

        <Link href={`/${locale}/projects/${projectId}/work-packages`}>
          <Card className="p-5 transition-shadow hover:shadow-hover">
            <div className="flex items-center justify-between">
              <Package className="h-5 w-5 text-primary" />
              <ArrowRight className="h-4 w-4 text-[var(--ink-3)]" />
            </div>
            <h3 className="mt-3 font-semibold text-[var(--ink)]">
              {t("workPackagesTitle")}
            </h3>
            <p className="mt-1 text-xs text-[var(--ink-2)]">
              {t("workPackagesSubtitle")}
            </p>
          </Card>
        </Link>

        <Link href={`/${locale}/projects/${projectId}/members`}>
          <Card className="p-5 transition-shadow hover:shadow-hover">
            <div className="flex items-center justify-between">
              <Users className="h-5 w-5 text-primary" />
              <ArrowRight className="h-4 w-4 text-[var(--ink-3)]" />
            </div>
            <h3 className="mt-3 font-semibold text-[var(--ink)]">
              {t("membersTitle")}
            </h3>
            <p className="mt-1 text-xs text-[var(--ink-2)]">
              {t("membersSubtitle")}
            </p>
          </Card>
        </Link>
      </div>

      <Card className="p-5">
        <h3 className="text-sm font-semibold text-[var(--ink)]">
          {t("contractMetadata")}
        </h3>
        <dl className="mt-4 grid gap-4 text-sm sm:grid-cols-2 lg:grid-cols-4">
          <div>
            <dt className="text-[var(--ink-3)]">{t("code")}</dt>
            <dd className="mt-1 font-mono font-medium text-[var(--ink)]">{project.code}</dd>
          </div>
          <div>
            <dt className="text-[var(--ink-3)]">{t("currency")}</dt>
            <dd className="mt-1 font-medium text-[var(--ink)]">{project.contractCurrency}</dd>
          </div>
          <div>
            <dt className="text-[var(--ink-3)]">{t("plannedStart")}</dt>
            <dd className="mt-1 font-medium text-[var(--ink)]">{project.plannedStartDate ?? "—"}</dd>
          </div>
          <div>
            <dt className="text-[var(--ink-3)]">{t("plannedEnd")}</dt>
            <dd className="mt-1 font-medium text-[var(--ink)]">{project.plannedEndDate ?? "—"}</dd>
          </div>
        </dl>
        <div className="mt-4 flex items-center gap-2 text-caption text-muted-foreground">
          <CheckCircle2 className="h-4 w-4 text-primary" aria-hidden />
          <span className="num">ETag {etag ?? "—"}</span>
        </div>
      </Card>
    </div>
  );
}
