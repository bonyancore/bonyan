"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { CalendarDays, Lock, Plus, RotateCcw } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { useCan } from "@/features/authorization/hooks/use-can";
import { PERMISSIONS } from "@/features/authorization";
import { CostNav } from "@/features/budgets/components/cost-nav";
import {
  useCloseCostPeriod,
  useCostPeriod,
  useCostPeriods,
  useGetOrCreateCostPeriod,
  usePrepareCostPeriod,
  useReopenCostPeriod,
} from "../queries";
import { formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";

export function CostPeriodsView() {
  const t = useTranslations("costPeriods");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();
  const canView = useCan(PERMISSIONS.COST_PERIOD_VIEW);
  const canPrepare = useCan(PERMISSIONS.COST_PERIOD_PREPARE);
  const canClose = useCan(PERMISSIONS.COST_PERIOD_CLOSE);
  const canReopen = useCan(PERMISSIONS.COST_PERIOD_REOPEN);
  const { push } = useToast();
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [yearFilter, setYearFilter] = useState<string>("");
  const [actionError, setActionError] = useState<string | null>(null);
  const [openYear, setOpenYear] = useState<string>(() => String(new Date().getFullYear()));
  const [openMonth, setOpenMonth] = useState<string>(() => String(new Date().getMonth() + 1));
  const [reopenOpen, setReopenOpen] = useState(false);
  const [reopenReason, setReopenReason] = useState("");

  const periodsQuery = useCostPeriods(
    activeProjectId ?? undefined,
    yearFilter ? Number(yearFilter) : undefined,
  );
  const detailQuery = useCostPeriod(selectedId ?? undefined);
  const openPeriodMutation = useGetOrCreateCostPeriod(activeProjectId ?? undefined);
  const prepareMutation = usePrepareCostPeriod(activeProjectId ?? undefined);
  const closeMutation = useCloseCostPeriod(activeProjectId ?? undefined);
  const reopenMutation = useReopenCostPeriod(activeProjectId ?? undefined);

  if (!canView) {
    return (
      <>
        <CostNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }
  if (!activeProjectId) {
    return (
      <>
        <CostNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      </>
    );
  }

  const periods = periodsQuery.data ?? [];

  return (
    <>
      <CostNav />
      <PageHeader title={t("title")} subtitle={t("subtitle")} />
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div className="flex items-end gap-2">
          <label className="text-caption text-muted-foreground" htmlFor="year-filter">
            {t("year")}
          </label>
          <Input
            id="year-filter"
            type="number"
            className="h-9 w-24"
            value={yearFilter}
            onChange={(e) => setYearFilter(e.target.value)}
            placeholder={t("allYears")}
          />
        </div>

        {canPrepare ? (
          <div className="flex flex-wrap items-end gap-2">
            <Input
              type="number"
              className="num h-9 w-24"
              value={openYear}
              onChange={(e) => setOpenYear(e.target.value)}
              aria-label={t("year")}
            />
            <Input
              type="number"
              min={1}
              max={12}
              className="num h-9 w-20"
              value={openMonth}
              onChange={(e) => setOpenMonth(e.target.value)}
              aria-label={t("month")}
            />
            <Button
              size="sm"
              disabled={openPeriodMutation.isPending}
              onClick={() => {
                setActionError(null);
                openPeriodMutation.mutate(
                  { year: Number(openYear), month: Number(openMonth) },
                  {
                    onSuccess: (res) => {
                      const created = ((res as { data?: { id?: string } }).data ?? res) as { id?: string };
                      if (created?.id) setSelectedId(created.id);
                      push(t("periodOpenedOk"), "ok");
                    },
                    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                  },
                );
              }}
            >
              <Plus className="h-4 w-4" aria-hidden />
              {t("openPeriod")}
            </Button>
          </div>
        ) : null}
      </div>

      {periodsQuery.isLoading ? (
        <div className="space-y-2" role="status">
          {[0, 1, 2].map((i) => (
            <Card key={i} className="h-16 animate-pulse" />
          ))}
        </div>
      ) : periodsQuery.isError ? (
        <InfoBanner tone="danger">{tErrors(resolveErrorKey(periodsQuery.error))}</InfoBanner>
      ) : periods.length === 0 ? (
        <EmptyState title={t("noPeriods")} />
      ) : (
        <div className="grid gap-4 lg:grid-cols-2">
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("year")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("month")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("snapshotVersion")}</th>
                  </tr>
                </thead>
                <tbody>
                  {periods.map((p) => (
                    <tr
                      key={p.id}
                      tabIndex={0}
                      className={`cursor-pointer border-b border-border last:border-0 hover:bg-hover focus-visible:bg-hover ${selectedId === p.id ? "bg-hover" : ""}`}
                      onClick={() => setSelectedId(p.id)}
                      onKeyDown={(event) => {
                        if (event.key === "Enter" || event.key === " ") {
                          event.preventDefault();
                          setSelectedId(p.id);
                        }
                      }}
                    >
                      <td className="px-3 py-2">{p.year}</td>
                      <td className="px-3 py-2">{p.month}</td>
                      <td className="px-3 py-2">{p.status}</td>
                      <td className="num px-3 py-2">{p.snapshotVersion}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>

          <Card className="space-y-3 p-5">
            {!selectedId ? (
              <EmptyState
                icon={<CalendarDays className="h-6 w-6" />}
                title={t("selectPeriod")}
              />
            ) : detailQuery.isLoading ? (
              <Card className="h-32 animate-pulse" />
            ) : detailQuery.isError ? (
              <InfoBanner tone="danger">{tErrors(resolveErrorKey(detailQuery.error))}</InfoBanner>
            ) : detailQuery.data ? (
              <>
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <Overline>{t("detail")}</Overline>
                  <div className="flex flex-wrap gap-2">
                    {canPrepare && detailQuery.data.status === "open" ? (
                      <Button
                        size="sm"
                        disabled={prepareMutation.isPending}
                        onClick={() => {
                          setActionError(null);
                          prepareMutation.mutate(
                            { id: detailQuery.data.id, ifMatch: `"${detailQuery.data.rowVersion}"` },
                            {
                              onSuccess: () => push(t("preparedOk"), "ok"),
                              onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                            },
                          );
                        }}
                      >
                        {t("preparePeriod")}
                      </Button>
                    ) : null}
                    {canClose && detailQuery.data.status === "prepared" ? (
                      <Button
                        size="sm"
                        disabled={closeMutation.isPending}
                        onClick={() => {
                          setActionError(null);
                          closeMutation.mutate(
                            { id: detailQuery.data.id, ifMatch: `"${detailQuery.data.rowVersion}"` },
                            {
                              onSuccess: () => push(t("closedOk"), "ok"),
                              onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                            },
                          );
                        }}
                      >
                        <Lock className="h-3.5 w-3.5" aria-hidden />
                        {t("closePeriod")}
                      </Button>
                    ) : null}
                    {canReopen && detailQuery.data.status === "closed" ? (
                      <Button
                        size="sm"
                        variant="outline"
                        onClick={() => setReopenOpen((prev) => !prev)}
                      >
                        <RotateCcw className="h-3.5 w-3.5" aria-hidden />
                        {t("reopenPeriod")}
                      </Button>
                    ) : null}
                  </div>
                </div>

                {detailQuery.data.status === "closed" ? (
                  <InfoBanner tone="info">{t("closedReadOnlyNotice")}</InfoBanner>
                ) : null}

                <div className="grid grid-cols-2 gap-2 text-ui">
                  <span className="text-muted-foreground">{t("status")}</span>
                  <span>
                    <StatusChip tone={detailQuery.data.status === "closed" ? "neutral" : detailQuery.data.status === "prepared" ? "warn" : "ok"}>
                      {detailQuery.data.status}
                    </StatusChip>
                  </span>
                  <span className="text-muted-foreground">{t("preparedAt")}</span>
                  <span>
                    {detailQuery.data.preparedAt
                      ? formatDateValue(detailQuery.data.preparedAt, { locale, numerals })
                      : "—"}
                  </span>
                  <span className="text-muted-foreground">{t("closedAt")}</span>
                  <span>
                    {detailQuery.data.closedAt
                      ? formatDateValue(detailQuery.data.closedAt, { locale, numerals })
                      : "—"}
                  </span>
                  <span className="text-muted-foreground">{t("reopenReason")}</span>
                  <span>{detailQuery.data.reopenReason ?? "—"}</span>
                </div>

                {reopenOpen ? (
                  <div className="space-y-2 border-t border-border pt-3">
                    <Field id="reopen-reason" label={t("reopenReason")}>
                      <Input
                        id="reopen-reason"
                        value={reopenReason}
                        onChange={(e) => setReopenReason(e.target.value)}
                      />
                    </Field>
                    <div className="flex justify-end gap-2">
                      <Button size="sm" variant="ghost" onClick={() => setReopenOpen(false)}>
                        {t("cancel")}
                      </Button>
                      <Button
                        size="sm"
                        disabled={!reopenReason.trim() || reopenMutation.isPending}
                        onClick={() => {
                          setActionError(null);
                          reopenMutation.mutate(
                            {
                              id: detailQuery.data.id,
                              reason: reopenReason.trim(),
                              ifMatch: `"${detailQuery.data.rowVersion}"`,
                            },
                            {
                              onSuccess: () => {
                                setReopenOpen(false);
                                setReopenReason("");
                                push(t("reopenedOk"), "ok");
                              },
                              onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                            },
                          );
                        }}
                      >
                        {t("confirmReopen")}
                      </Button>
                    </div>
                  </div>
                ) : null}
              </>
            ) : null}
          </Card>
        </div>
      )}
    </>
  );
}