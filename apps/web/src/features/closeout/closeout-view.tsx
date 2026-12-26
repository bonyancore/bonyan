"use client";

import * as React from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { Plus } from "lucide-react";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { EmptyState } from "@/components/ui/empty-state";
import { ErrorState } from "@/components/ui/error-state";
import { Field, Input, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { RegisterSkeleton } from "@/components/ui/skeleton";
import { StatTile } from "@/components/ui/stat-tile";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { useActiveProject } from "@/features/projects/active-project";
import { SiteNav } from "@/features/site-requests/components/site-nav";
import { tenantQueryKey } from "@/features/tenancy";
import { Link } from "@/i18n/navigation";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  closePunchItem,
  completeHandoverPackage,
  listPunchItems,
  raisePunchItem,
  type PunchItemDetail,
} from "./api";

const SEVERITIES = ["low", "medium", "high"] as const;
const PHASES = ["pre_handover", "dlp", "final_inspection"] as const;

export function CloseoutView() {
  const t = useTranslations("closeout");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const qc = useQueryClient();
  const { user, can } = useAuth();
  const tenantId = user?.tenantId;
  const { activeProject } = useActiveProject();
  const projectId = activeProject?.id;
  const canManage = can(PERMISSIONS.CLOSEOUT_PUNCH_ITEM_MANAGE);

  const [statusFilter, setStatusFilter] = React.useState("");
  const [raiseOpen, setRaiseOpen] = React.useState(false);
  const [title, setTitle] = React.useState("");
  const [description, setDescription] = React.useState("");
  const [severity, setSeverity] = React.useState<(typeof SEVERITIES)[number]>("medium");
  const [phase, setPhase] = React.useState<(typeof PHASES)[number]>("pre_handover");
  const [isCritical, setIsCritical] = React.useState(false);
  const [actionError, setActionError] = React.useState<string | null>(null);
  const [handoverOpen, setHandoverOpen] = React.useState(false);
  const [handoverType, setHandoverType] = React.useState("initial");
  const [handoverDate, setHandoverDate] = React.useState(() => new Date().toISOString().slice(0, 10));
  const [handoverSuccess, setHandoverSuccess] = React.useState(false);

  const queryKey = tenantQueryKey(tenantId, "closeout-punch-items", projectId ?? "", statusFilter);

  const listQuery = useQuery({
    queryKey,
    queryFn: ({ signal }) =>
      listPunchItems(
        { projectId: projectId!, status: statusFilter || undefined },
        signal,
      ),
    enabled: Boolean(tenantId && projectId),
  });

  const invalidate = () => {
    void qc.invalidateQueries({
      queryKey: tenantQueryKey(tenantId, "closeout-punch-items", projectId ?? ""),
    });
  };

  const raiseMutation = useMutation({
    mutationFn: () =>
      raisePunchItem({
        projectId: projectId!,
        workPackageId: null,
        title: title.trim(),
        description: description.trim() || null,
        severity,
        isCritical,
        phase,
      }),
    onSuccess: () => {
      setRaiseOpen(false);
      setTitle("");
      setDescription("");
      setSeverity("medium");
      setPhase("pre_handover");
      setIsCritical(false);
      setActionError(null);
      invalidate();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const closeMutation = useMutation({
    mutationFn: (id: string) => closePunchItem(id),
    onSuccess: () => {
      setActionError(null);
      invalidate();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const handoverMutation = useMutation({
    mutationFn: () =>
      completeHandoverPackage({
        projectId: projectId!,
        contractId: null,
        handoverType,
        handoverCompletedOn: handoverDate,
        openCriticalCount: criticalOpenCount,
        openCount,
      }),
    onSuccess: () => {
      setHandoverOpen(false);
      setActionError(null);
      setHandoverSuccess(true);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const items: PunchItemDetail[] = listQuery.data ?? [];
  const openCount = items.filter((i) => i.status === "open").length;
  const criticalOpenCount = items.filter((i) => i.status === "open" && i.isCritical).length;
  const closedCount = items.filter((i) => i.status === "closed").length;

  return (
    <>
      <SiteNav />
      <PageHeader
        title={t("registerTitle")}
        subtitle={t("registerSubtitle")}
        actions={
          canManage && projectId ? (
            <div className="flex flex-wrap gap-2">
              <Button size="sm" variant="outline" onClick={() => setHandoverOpen(true)}>
                {t("completeHandover")}
              </Button>
              <Button size="sm" onClick={() => setRaiseOpen(true)}>
                <Plus className="size-4" aria-hidden />
                {t("raisePunchItem")}
              </Button>
            </div>
          ) : null
        }
      />

      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      {handoverSuccess ? <InfoBanner tone="info">{t("handoverCompletedOk")}</InfoBanner> : null}

      {!projectId ? (
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      ) : listQuery.isLoading ? (
        <RegisterSkeleton rows={5} />
      ) : listQuery.isError ? (
        <ErrorState
          title={t("loadErrorTitle")}
          onRetry={() => void listQuery.refetch()}
        />
      ) : (
        <div className="flex flex-col gap-5">
          <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
            <StatTile label={t("tileTotal")} value={String(items.length)} />
            <StatTile label={t("tileOpen")} value={String(openCount)} />
            <StatTile label={t("tileCriticalOpen")} value={String(criticalOpenCount)} />
            <StatTile label={t("tileClosed")} value={String(closedCount)} />
          </div>

          <div className="flex flex-wrap items-end gap-3">
            <div className="flex flex-col gap-1">
              <label htmlFor="closeout-status-filter" className="text-caption text-muted-foreground">
                {t("status")}
              </label>
              <select
                id="closeout-status-filter"
                value={statusFilter}
                onChange={(e) => setStatusFilter(e.target.value)}
                className="h-9 rounded-md border border-input bg-card px-2.5 text-ui"
              >
                <option value="">{t("allStatuses")}</option>
                <option value="open">{t("statusOpen")}</option>
                <option value="closed">{t("statusClosed")}</option>
              </select>
            </div>
          </div>

          {items.length === 0 ? (
            <EmptyState
              title={t("emptyTitle")}
              description={t("emptyBody")}
            />
          ) : (
            <Card className="overflow-x-auto">
              <table className="w-full border-collapse text-start text-sm">
                <thead>
                  <tr className="border-b-2 border-ink-900 text-overline text-ink-600">
                    <th className="px-4 py-3 text-start font-medium">{t("punchNo")}</th>
                    <th className="px-4 py-3 text-start font-medium">{t("titleLabel")}</th>
                    <th className="px-4 py-3 text-start font-medium">{t("severity")}</th>
                    <th className="px-4 py-3 text-start font-medium">{t("phase")}</th>
                    <th className="px-4 py-3 text-start font-medium">{t("status")}</th>
                    {canManage ? (
                      <th className="px-4 py-3 text-end font-medium">{t("actions")}</th>
                    ) : null}
                  </tr>
                </thead>
                <tbody>
                  {items.map((item) => (
                    <tr key={item.id} className="border-b last:border-b-0 hover:bg-hover">
                      <td className="px-4 py-3">
                        <Link
                          href={`/site/closeout/punch-items/${item.id}`}
                          className="num font-medium text-primary hover:underline"
                        >
                          {item.punchNo}
                        </Link>
                      </td>
                      <td className="px-4 py-3 font-medium">
                        {item.title}
                        {item.isCritical ? (
                          <Chip tone="danger" className="ms-2">
                            {t("critical")}
                          </Chip>
                        ) : null}
                      </td>
                      <td className="px-4 py-3 text-ink-700">{item.severity}</td>
                      <td className="px-4 py-3 text-ink-700">{item.phase}</td>
                      <td className="px-4 py-3">
                        <Chip tone={item.status === "closed" ? "ok" : "warn"}>
                          {item.status}
                        </Chip>
                      </td>
                      {canManage ? (
                        <td className="px-4 py-3 text-end">
                          {item.status === "open" ? (
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={closeMutation.isPending}
                              onClick={() => closeMutation.mutate(item.id)}
                            >
                              {t("closeAction")}
                            </Button>
                          ) : null}
                        </td>
                      ) : null}
                    </tr>
                  ))}
                </tbody>
              </table>
            </Card>
          )}
        </div>
      )}

      <ConfirmDialog
        open={raiseOpen}
        onOpenChange={setRaiseOpen}
        title={t("raisePunchItem")}
        confirmLabel={t("raiseSubmit")}
        cancelLabel={tCommon("cancel")}
        loading={raiseMutation.isPending}
        disabled={!title.trim()}
        onConfirm={() => raiseMutation.mutate()}
      >
        <div className="space-y-3">
          <Field id="punch-title" label={t("titleLabel")} required>
            <Input
              id="punch-title"
              value={title}
              onChange={(e) => setTitle(e.target.value)}
            />
          </Field>
          <Field id="punch-desc" label={t("description")}>
            <Textarea
              id="punch-desc"
              value={description}
              onChange={(e) => setDescription(e.target.value)}
            />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="punch-severity" label={t("severity")}>
              <select
                id="punch-severity"
                value={severity}
                onChange={(e) => setSeverity(e.target.value as (typeof SEVERITIES)[number])}
                className="h-10 w-full rounded-md border border-input bg-card px-3 text-ui"
              >
                {SEVERITIES.map((s) => (
                  <option key={s} value={s}>
                    {s}
                  </option>
                ))}
              </select>
            </Field>
            <Field id="punch-phase" label={t("phase")}>
              <select
                id="punch-phase"
                value={phase}
                onChange={(e) => setPhase(e.target.value as (typeof PHASES)[number])}
                className="h-10 w-full rounded-md border border-input bg-card px-3 text-ui"
              >
                {PHASES.map((p) => (
                  <option key={p} value={p}>
                    {p}
                  </option>
                ))}
              </select>
            </Field>
          </div>
          <label className="flex items-center gap-2 text-ui">
            <input
              type="checkbox"
              checked={isCritical}
              onChange={(e) => setIsCritical(e.target.checked)}
              className="size-4 accent-primary"
            />
            <span>{t("critical")}</span>
          </label>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={handoverOpen}
        onOpenChange={setHandoverOpen}
        title={t("completeHandoverTitle")}
        confirmLabel={t("completeHandover")}
        cancelLabel={tCommon("cancel")}
        loading={handoverMutation.isPending}
        disabled={!handoverDate}
        onConfirm={() => handoverMutation.mutate()}
      >
        <div className="space-y-3">
          <Field id="handover-type" label={t("handoverType")}>
            <select
              id="handover-type"
              value={handoverType}
              onChange={(e) => setHandoverType(e.target.value)}
              className="h-10 w-full rounded-md border border-input bg-card px-3 text-ui"
            >
              <option value="initial">initial</option>
              <option value="final">final</option>
              <option value="partial">partial</option>
            </select>
          </Field>
          <Field id="handover-date" label={t("handoverDate")} required>
            <Input
              id="handover-date"
              type="date"
              value={handoverDate}
              onChange={(e) => setHandoverDate(e.target.value)}
            />
          </Field>
        </div>
      </ConfirmDialog>
    </>
  );
}
