"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Boxes } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  approveMaterial,
  deactivateMaterial,
  reactivateMaterial,
  type MaterialSummary,
} from "../api";
import { masterDataKeys } from "../keys";
import { useMaterials } from "../queries";

export function MaterialsView() {
  const t = useTranslations("masterDataMaterials");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const qc = useQueryClient();
  const { push } = useToast();

  const canView = useCan(PERMISSIONS.CORE_MATERIAL_VIEW);
  const canApprove = useCan(PERMISSIONS.CORE_MATERIAL_APPROVE);
  const canManage = useCan(PERMISSIONS.CORE_MATERIAL_MANAGE);

  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);

  const query = useMaterials();

  const invalidate = () =>
    qc.invalidateQueries({ queryKey: masterDataKeys.materials(tenantId) });

  const approveMutation = useMutation({
    mutationFn: ({ id, rowVersion }: { id: string; rowVersion: number }) =>
      approveMaterial(id, `"${rowVersion}"`),
    onSuccess: () => {
      invalidate();
      push(t("approvedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const deactivateMutation = useMutation({
    mutationFn: ({ id, rowVersion }: { id: string; rowVersion: number }) =>
      deactivateMaterial(id, `"${rowVersion}"`),
    onSuccess: () => {
      invalidate();
      push(t("deactivatedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const reactivateMutation = useMutation({
    mutationFn: ({ id, rowVersion }: { id: string; rowVersion: number }) =>
      reactivateMaterial(id, `"${rowVersion}"`),
    onSuccess: () => {
      invalidate();
      push(t("reactivatedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const items = useMemo(() => {
    const raw = ((query.data as { data?: MaterialSummary[] } | undefined)?.data ?? []) as MaterialSummary[];
    const term = search.trim().toLowerCase();
    return raw.filter((m) => {
      if (statusFilter && m.status !== statusFilter) return false;
      if (!term) return true;
      return (
        m.code.toLowerCase().includes(term) ||
        m.nameEn.toLowerCase().includes(term) ||
        m.nameAr.toLowerCase().includes(term)
      );
    });
  }, [query.data, search, statusFilter]);

  if (!canView) {
    return (
      <>
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }

  return (
    <>
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      <InfoBanner tone="info">{t("unsupportedNote")}</InfoBanner>
      <div className="space-y-4">
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

        <Card className="flex flex-wrap items-center gap-3 p-4">
          <Input
            className="h-9 min-w-[200px] flex-1"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t("searchPlaceholder")}
            aria-label={t("searchPlaceholder")}
          />
          <Select
            className="h-9 w-44"
            value={statusFilter}
            onChange={(e) => setStatusFilter(e.target.value)}
            aria-label={t("status")}
          >
            <option value="">{t("allStatuses")}</option>
            <option value="draft">{t("statusDraft")}</option>
            <option value="active">{t("statusActive")}</option>
            <option value="inactive">{t("statusInactive")}</option>
          </Select>
        </Card>

        {query.isLoading ? (
          <Card className="h-44 animate-pulse" />
        ) : query.isError ? (
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => query.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(query.error))}</InfoBanner>
        ) : items.length === 0 ? (
          <EmptyState icon={<Boxes className="h-6 w-6" />} title={t("emptyTitle")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("code")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("name")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("baseUnit")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    <th className="px-3 py-2 text-end font-medium">{t("actions")}</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map((m) => (
                    <tr key={m.id} className="border-b border-border/60 last:border-0">
                      <td className="px-3 py-2 font-medium text-foreground"><span className="num">{m.code}</span></td>
                      <td className="px-3 py-2 text-foreground">
                        {locale === "ar" ? m.nameAr || m.nameEn : m.nameEn || m.nameAr}
                      </td>
                      <td className="px-3 py-2 text-muted-foreground">{m.baseUnitCode}</td>
                      <td className="px-3 py-2">
                        <StatusChip
                          tone={
                            m.status === "active"
                              ? "ok"
                              : m.status === "inactive"
                                ? "neutral"
                                : "info"
                          }
                        >
                          {m.status}
                        </StatusChip>
                      </td>
                      <td className="px-3 py-2 text-end">
                        <div className="flex justify-end gap-2">
                          {canApprove && m.status === "draft" ? (
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={approveMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                approveMutation.mutate({ id: m.id, rowVersion: m.rowVersion });
                              }}
                            >
                              {t("approve")}
                            </Button>
                          ) : null}
                          {canManage && m.status === "active" ? (
                            <Button
                              size="sm"
                              variant="ghost"
                              disabled={deactivateMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                deactivateMutation.mutate({ id: m.id, rowVersion: m.rowVersion });
                              }}
                            >
                              {t("deactivate")}
                            </Button>
                          ) : null}
                          {canManage && m.status === "inactive" ? (
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={reactivateMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                reactivateMutation.mutate({ id: m.id, rowVersion: m.rowVersion });
                              }}
                            >
                              {t("reactivate")}
                            </Button>
                          ) : null}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        )}
      </div>
    </>
  );
}
