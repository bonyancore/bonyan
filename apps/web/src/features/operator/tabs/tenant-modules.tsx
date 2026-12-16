"use client";

import { useMemo } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Card } from "@/components/ui/card";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import type { ModuleEntitlementDto } from "@/features/entitlements";
import type { TenantDetailDto } from "../api";
import { formatLimits } from "../forms";
import { useCatalog } from "../queries";
import {
  getDaysRemaining,
  getEntitlementStatus,
  useEntitlementStatusMap,
} from "../status-maps";

export function TenantModulesTab({
  operatorId,
  detail,
}: {
  operatorId: string;
  detail: TenantDetailDto;
}) {
  const t = useTranslations("operator");
  const locale = useLocale();
  const statusMap = useEntitlementStatusMap();

  const { data: catalog } = useCatalog(operatorId);

  const moduleNames = useMemo(() => {
    const map = new Map<string, { ar: string; en: string }>();
    for (const mod of catalog?.modules ?? []) {
      map.set(mod.code, { ar: mod.nameAr, en: mod.nameEn });
    }
    return map;
  }, [catalog]);

  const moduleLabel = (moduleCode: string) => {
    const names = moduleNames.get(moduleCode);
    if (!names) return moduleCode;
    return locale === "ar" ? names.ar : names.en;
  };

  const columns: DataTableColumn<ModuleEntitlementDto>[] = [
    {
      key: "module",
      header: t("colModule"),
      render: (module) => (
        <div>
          <div className="font-semibold text-foreground">{moduleLabel(module.moduleCode)}</div>
          <div className="num font-mono text-caption text-muted-foreground">{module.moduleCode}</div>
        </div>
      ),
    },
    {
      key: "source",
      header: t("colSource"),
      render: (module) => (
        <div className="space-y-1">
          <div className="text-caption">{module.source ?? "—"}</div>
          {module.planCode ? (
            <div className="num font-mono text-caption text-muted-foreground">{module.planCode}</div>
          ) : null}
        </div>
      ),
    },
    {
      key: "status",
      header: t("colStatus"),
      render: (module) => {
        const stored = module.storedStatus
          ? statusMap[getEntitlementStatus(module.storedStatus)].label
          : t("statusInherited");
        const effective = statusMap[getEntitlementStatus(module.effectiveStatus)];
        const days = getDaysRemaining(module.endsOn);
        return (
          <div className="space-y-1">
            <StatusChip tone={effective.tone}>{effective.label}</StatusChip>
            <div className="text-caption text-muted-foreground">{stored}</div>
            {module.effectiveStatus === "Trial" && days !== undefined ? (
              <div className="num text-caption text-info-800">{t("daysLeft", { days })}</div>
            ) : null}
          </div>
        );
      },
    },
    {
      key: "dates",
      header: t("colEndsOn"),
      render: (module) => (
        <div className="num font-mono text-caption">
          <div>{module.startsOn ?? "—"}</div>
          <div className="text-muted-foreground">{module.endsOn ?? "—"}</div>
        </div>
      ),
    },
    {
      key: "limits",
      header: t("colLimits"),
      render: (module) => (
        <div className="num font-mono text-caption">
          {Object.keys(module.limits).length > 0 ? formatLimits(module.limits) : "—"}
        </div>
      ),
    },
    {
      key: "features",
      header: t("colFeatures"),
      render: (module) => (
        <div className="flex max-w-56 flex-wrap gap-1">
          {module.features.length > 0 ? (
            module.features.map((feature) => (
              <StatusChip key={feature} tone="neutral">
                {feature}
              </StatusChip>
            ))
          ) : (
            <span className="text-caption text-muted-foreground">{t("noFeatures")}</span>
          )}
        </div>
      ),
    },
  ];

  return (
    <div className="space-y-4">
      <Card className="space-y-3 p-6">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <h2 className="text-h2 font-semibold text-foreground">{t("tabModules")}</h2>
        </div>
        <p className="text-caption text-muted-foreground">{t("modulesHint")}</p>
        {detail.entitlements.length === 0 ? (
          <InfoBanner tone="info">{t("emptyEntitlements")}</InfoBanner>
        ) : (
          <DataTable
            columns={columns}
            rows={detail.entitlements}
            getRowKey={(module) => module.moduleCode}
            caption={t("tabModules")}
          />
        )}
      </Card>
    </div>
  );
}