"use client";

import { Fragment, useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { AlertTriangle, TrendingDown } from "lucide-react";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { Input, Select } from "@/components/ui/field";
import { Button } from "@/components/ui/button";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS } from "@/features/authorization";
import { useCan } from "@/features/authorization/hooks/use-can";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue, formatNumber } from "@/lib/format";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field } from "@/components/ui/field";
import { tenantQueryKey } from "@/features/tenancy";
import { getForecastSettings, updateForecastSettings } from "../api";
import { useCashForecast, usePayables, useReceivables } from "../queries";
import { ActionCard } from "@/components/ui/action-card";
import { BarSeries } from "@/components/ui/bar-series";
import { KpiRow } from "@/components/ui/kpi-row";
import { StatTile } from "@/components/ui/stat-tile";
import { CashNav } from "./cash-nav";
import { CashForecastExtras } from "./cash-forecast-extras";
import { CashForecastChart } from "./cash-forecast-chart";

export function CashForecastView() {
  const t = useTranslations("cashForecast");
  const tNav = useTranslations("nav");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();

  const canView = useCan(PERMISSIONS.CASH_FORECAST_VIEW);
  const canPlan = useCan(PERMISSIONS.CASH_PAYABLE_PLAN);
  const canViewPayables = useCan(PERMISSIONS.CASH_PAYABLE_VIEW);
  const canViewReceivables = useCan(PERMISSIONS.CASH_RECEIVABLE_VIEW);
  const qc = useQueryClient();
  const tenantId = user?.tenantId;

  const [weeks, setWeeks] = useState<number>(13);
  const [floorAmount, setFloorAmount] = useState<string>("0");
  const [expandedWeeks, setExpandedWeeks] = useState<Set<number>>(new Set());
  const [tableOpen, setTableOpen] = useState(false);
  const [settingsOpen, setSettingsOpen] = useState(false);
  const [openingBalanceAmount, setOpeningBalanceAmount] = useState("0");
  const [openingBalanceDate, setOpeningBalanceDate] = useState("");
  const [settingsError, setSettingsError] = useState<string | null>(null);

  const settingsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "cash-forecast-settings"),
    queryFn: ({ signal }) => getForecastSettings(activeProjectId!, signal),
    enabled: Boolean(tenantId && canView && activeProjectId),
  });

  const saveSettingsMutation = useMutation({
    mutationFn: () =>
      updateForecastSettings(activeProjectId!, {
        openingBalanceAmount: Number(openingBalanceAmount) || 0,
        currency: currency || null,
        openingBalanceDate: openingBalanceDate.trim() || null,
      }),
    onSuccess: () => {
      setSettingsOpen(false);
      setSettingsError(null);
      void qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "cash-forecast-settings") });
      void forecastQuery.refetch();
    },
    onError: (err) => setSettingsError(tErrors(resolveErrorKey(err))),
  });

  const parsedFloor = Number(floorAmount);
  const forecastQuery = useCashForecast({
    projectId: activeProjectId ?? undefined,
    weeks,
    floorAmount: Number.isFinite(parsedFloor) ? parsedFloor : 0,
  });

  const payablesQuery = usePayables({
    projectId: canViewPayables ? (activeProjectId ?? undefined) : undefined,
    paidOnly: false,
    pageSize: 50,
  });
  const receivablesQuery = useReceivables({
    projectId: canViewReceivables ? (activeProjectId ?? undefined) : undefined,
    receivedOnly: false,
    pageSize: 50,
  });

  const today = new Date().toISOString().slice(0, 10);
  const overduePayables = useMemo(
    () => (payablesQuery.data ?? []).filter((p) => !p.paid && p.dueDate < today),
    [payablesQuery.data, today],
  );
  const overdueReceivables = useMemo(
    () => (receivablesQuery.data ?? []).filter((r) => !r.received && r.expectedDate < today),
    [receivablesQuery.data, today],
  );

  const currency = activeProject?.contractCurrency ?? "";

  if (!canView) {
    return (
      <>
        <CashNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }

  if (!activeProjectId) {
    return (
      <>
        <CashNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState
          icon={<TrendingDown className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
          nextStep={{ label: tNav("projects"), href: "/projects" }}
        />
      </>
    );
  }

  const forecast = forecastQuery.data;
  const firstWeek = forecast?.positions[0];
  const lastWeek = forecast?.positions[forecast.positions.length - 1];

  return (
    <>
      <CashNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          canPlan ? (
            <Button
              size="sm"
              variant="outline"
              onClick={() => {
                setOpeningBalanceAmount(String(settingsQuery.data?.openingBalanceAmount ?? 0));
                setOpeningBalanceDate(settingsQuery.data?.openingBalanceDate ?? "");
                setSettingsError(null);
                setSettingsOpen(true);
              }}
            >
              {t("settingsButton")}
            </Button>
          ) : null
        }
      />

      <ConfirmDialog
        open={settingsOpen}
        onOpenChange={setSettingsOpen}
        title={t("settingsTitle")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={saveSettingsMutation.isPending}
        onConfirm={() => saveSettingsMutation.mutate()}
      >
        <div className="space-y-3">
          {settingsError ? <InfoBanner tone="danger">{settingsError}</InfoBanner> : null}
          <Field id="fs-opening-balance" label={t("openingBalanceAmount")} required>
            <Input
              id="fs-opening-balance"
              type="number"
              className="num"
              value={openingBalanceAmount}
              onChange={(e) => setOpeningBalanceAmount(e.target.value)}
            />
          </Field>
          <Field id="fs-opening-date" label={t("openingBalanceDate")}>
            <Input
              id="fs-opening-date"
              type="date"
              value={openingBalanceDate}
              onChange={(e) => setOpeningBalanceDate(e.target.value)}
            />
          </Field>
        </div>
      </ConfirmDialog>

      <div className="space-y-4">
        <Card className="flex flex-wrap items-end gap-3 p-4">
          <div>
            <label className="mb-1 block text-caption text-muted-foreground" htmlFor="forecast-weeks">
              {t("horizon")}
            </label>
            <Select
              id="forecast-weeks"
              className="h-9 w-40"
              value={String(weeks)}
              onChange={(e) => setWeeks(Number(e.target.value))}
            >
              {[4, 8, 13, 26, 52].map((w) => (
                <option key={w} value={String(w)}>
                  {t("weeksCount", { count: w })}
                </option>
              ))}
            </Select>
          </div>
          <div>
            <label className="mb-1 block text-caption text-muted-foreground" htmlFor="forecast-floor">
              {t("floorAmount")}
            </label>
            <Input
              id="forecast-floor"
              type="number"
              className="num h-9 w-40"
              value={floorAmount}
              onChange={(e) => setFloorAmount(e.target.value)}
            />
          </div>
          {forecast?.generatedAt ? (
            <div className="ms-auto text-caption text-muted-foreground">
              {t("lastUpdated")}: {formatDateValue(forecast.generatedAt, { locale, numerals })}
              {currency ? ` · ${currency}` : ""}
            </div>
          ) : null}
        </Card>

        {forecastQuery.isLoading ? (
          <Card className="h-44 animate-pulse" />
        ) : forecastQuery.isError ? (
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => forecastQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(forecastQuery.error))}</InfoBanner>
        ) : forecast ? (
          <>
            <KpiRow>
              <StatTile
                label={t("openingBalance")}
                value={
                  firstWeek
                    ? formatCurrency(firstWeek.openingBalance, currency, { locale, numerals })
                    : "—"
                }
              />
              <StatTile
                label={t("closingProjected")}
                value={
                  lastWeek
                    ? formatCurrency(lastWeek.closingBalance, currency, { locale, numerals })
                    : "—"
                }
                tone={lastWeek && lastWeek.closingBalance < 0 ? "danger" : "default"}
              />
              <StatTile
                label={t("lowestBalance")}
                value={formatCurrency(forecast.lowestBalance, currency, { locale, numerals })}
                tone={forecast.lowestBalance < 0 ? "danger" : "default"}
              />
              <StatTile
                label={t("deficitWeeks")}
                value={formatNumber(forecast.deficitWeeks, { locale, numerals })}
                tone={forecast.deficitWeeks > 0 ? "danger" : "ok"}
              />
            </KpiRow>

            {forecast.positions.length > 0 ? (
              <Card className="space-y-3 p-4">
                <Overline>{t("closingProjected")}</Overline>
                <BarSeries
                  data={forecast.positions.map((pos) => ({
                    id: String(pos.weekNumber),
                    label: `W${pos.weekNumber}`,
                    value: pos.closingBalance,
                    negative: pos.isShortfall || pos.closingBalance < 0,
                    meta: formatDateValue(pos.weekStarting, { locale, numerals }),
                  }))}
                  formatValue={(v) => formatCurrency(v, currency, { locale, numerals })}
                  labelColumnHeader={t("week")}
                  valueColumnHeader={t("closingBalance")}
                  ariaLabel={t("closingProjected")}
                  onBarClick={(datum) => {
                    const weekNum = Number(datum.id);
                    setExpandedWeeks((prev) => {
                      const next = new Set(prev);
                      if (next.has(weekNum)) next.delete(weekNum);
                      else next.add(weekNum);
                      return next;
                    });
                  }}
                />
              </Card>
            ) : null}

            <Card className="space-y-2 p-4 text-caption">
              <div className="flex flex-wrap items-center gap-x-4 gap-y-1">
                <span className="font-medium text-foreground">{t("explanationTitle")}</span>
                <span>
                  {t("openingBalanceSource")}: {" "}
                  <span className="text-muted-foreground">{forecast.openingBalanceSource ?? "—"}</span>
                </span>
                {forecast.conservativeMinBalance != null ? (
                  <span>
                    {t("conservativeMinBalance")}: {" "}
                    <span className="num text-muted-foreground">
                      {formatCurrency(forecast.conservativeMinBalance, currency, { locale, numerals })}
                    </span>
                  </span>
                ) : null}
                {forecast.conservativeFirstShortfallWeek ? (
                  <span>
                    {t("conservativeFirstShortfall")}: {" "}
                    <span className="num text-muted-foreground">
                      {formatDateValue(forecast.conservativeFirstShortfallWeek, { locale, numerals })}
                      {forecast.conservativeDeficitAmount != null
                        ? ` (${formatCurrency(forecast.conservativeDeficitAmount, currency, { locale, numerals })})`
                        : ""}
                    </span>
                  </span>
                ) : null}
              </div>
              {(forecast.warnings ?? []).length > 0 ? (
                <ul className="list-disc space-y-1 ps-5 text-warn-900">
                  {(forecast.warnings ?? []).map((warning, idx) => (
                    <li key={idx}>{warning}</li>
                  ))}
                </ul>
              ) : null}
            </Card>

            {(forecast.deficitWeeks > 0 ||
              overduePayables.length > 0 ||
              overdueReceivables.length > 0) ? (
              <Card className="space-y-2 border-s-4 border-warn-700 p-4">
                <div className="flex items-center gap-2 text-ui font-medium text-foreground">
                  <AlertTriangle className="h-4 w-4 text-warn-700" aria-hidden />
                  <span>{t("alertsTitle")}</span>
                </div>
                <ul className="space-y-1 text-caption text-muted-foreground">
                  {forecast.deficitWeeks > 0 ? (
                    <li>{t("alertDeficitWeeks", { count: forecast.deficitWeeks })}</li>
                  ) : null}
                  {overduePayables.length > 0 ? (
                    <li>
                      {t("alertOverduePayables", { count: overduePayables.length })}{" "}
                      <Link href="/cash/payables" className="font-medium text-primary hover:underline">
                        {t("reviewPayables")}
                      </Link>
                    </li>
                  ) : null}
                  {overdueReceivables.length > 0 ? (
                    <li>
                      {t("alertOverdueReceivables", { count: overdueReceivables.length })}{" "}
                      <Link href="/cash/receivables" className="font-medium text-primary hover:underline">
                        {t("reviewReceivables")}
                      </Link>
                    </li>
                  ) : null}
                </ul>
              </Card>
            ) : null}

            <Card className="p-4">
              <CashForecastChart
                points={forecast.positions.map((pos) => ({
                  weekNumber: pos.weekNumber,
                  weekLabel: `W${pos.weekNumber}`,
                  openingBalance: pos.openingBalance,
                  expectedInflows: pos.expectedInflows,
                  expectedOutflows: pos.expectedOutflows,
                  closingBalance: pos.closingBalance,
                  isShortfall: pos.isShortfall,
                }))}
                currency={currency}
                floorAmount={Number.isFinite(parsedFloor) ? parsedFloor : 0}
                formatMoney={(v) => formatCurrency(v, currency, { locale, numerals })}
                formatAxisMoney={(v) => formatNumber(v, { locale, numerals, maximumFractionDigits: 0 })}
                loading={forecastQuery.isLoading}
              />
            </Card>

            <div className="grid gap-3 md:grid-cols-3">
              <ActionCard
                chipTone={forecast.deficitWeeks > 0 ? "danger" : "ok"}
                chipLabel={forecast.deficitWeeks > 0 ? t("shortfall") : t("healthy")}
                title={t("actionGapTitle")}
                description={
                  forecast.deficitWeeks > 0
                    ? t("alertDeficitWeeks", { count: forecast.deficitWeeks })
                    : t("actionGapHealthy")
                }
                action={
                  <Link
                    href="/cash/payables"
                    className="text-caption font-semibold text-primary hover:underline"
                  >
                    {t("reviewPayables")}
                  </Link>
                }
              />
              <ActionCard
                chipTone="info"
                chipLabel={t("settingsButton")}
                title={t("actionAssumptionsTitle")}
                description={`${t("openingBalanceSource")}: ${forecast.openingBalanceSource ?? "—"}`}
                action={
                  canPlan ? (
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() => {
                        setOpeningBalanceAmount(String(settingsQuery.data?.openingBalanceAmount ?? 0));
                        setOpeningBalanceDate(settingsQuery.data?.openingBalanceDate ?? "");
                        setSettingsError(null);
                        setSettingsOpen(true);
                      }}
                    >
                      {t("settingsButton")}
                    </Button>
                  ) : undefined
                }
              />
              <ActionCard
                chipTone="ai"
                chipLabel={t("actionScenarioTag")}
                title={t("actionScenarioTitle")}
                description={t("actionScenarioBody")}
              />
            </div>

            <Card className="overflow-hidden">
              <div className="flex items-center justify-between gap-2 border-b border-border px-4 py-3">
                <Overline>{t("weeklyDetailTitle")}</Overline>
                <Button
                  size="sm"
                  variant="ghost"
                  aria-expanded={tableOpen}
                  onClick={() => setTableOpen((open) => !open)}
                >
                  {tableOpen ? t("hideTable") : t("showTable")}
                </Button>
              </div>
              {tableOpen ? (
              <div className="overflow-x-auto">
                <table className="w-full border-collapse text-ui">
                  <thead>
                    <tr className="border-b border-border text-start text-caption text-muted-foreground">
                      <th className="px-3 py-2 text-start font-medium">{t("week")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("weekStarting")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("openingBalance")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("inflows")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("outflows")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("closingBalance")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {forecast.positions.map((pos) => {
                      const weekStart = new Date(pos.weekStarting);
                      const weekEnd = new Date(weekStart);
                      weekEnd.setDate(weekEnd.getDate() + 6);
                      const weekPayables = (payablesQuery.data ?? []).filter((p) => {
                        const d = new Date(p.dueDate);
                        return !p.paid && d >= weekStart && d <= weekEnd;
                      });
                      const isExpanded = expandedWeeks.has(pos.weekNumber);
                      return (
                      <Fragment key={pos.weekNumber}>
                      <tr className="border-b border-border/60 last:border-0">
                        <td className="px-3 py-2 font-medium text-foreground"><span className="num"><button
                            type="button"
                            className="inline-flex items-center gap-1 text-primary hover:underline"
                            onClick={() => {
                              setExpandedWeeks((prev) => {
                                const next = new Set(prev);
                                if (next.has(pos.weekNumber)) next.delete(pos.weekNumber);
                                else next.add(pos.weekNumber);
                                return next;
                              });
                            }}
                            aria-expanded={isExpanded}
                          >
                            {isExpanded ? "▾" : "▸"} W{pos.weekNumber}
                          </button></span></td>
                        <td className="px-3 py-2 text-muted-foreground"><span className="num">{formatDateValue(pos.weekStarting, { locale, numerals })}</span></td>
                        <td className="px-3 py-2"><span className="num">{formatCurrency(pos.openingBalance, currency, { locale, numerals })}</span></td>
                        <td className="px-3 py-2"><span className="num">{formatCurrency(pos.expectedInflows, currency, { locale, numerals })}</span></td>
                        <td className="px-3 py-2"><span className="num">{formatCurrency(pos.expectedOutflows, currency, { locale, numerals })}</span></td>
                        <td className="px-3 py-2 font-medium"><span className="num">{formatCurrency(pos.closingBalance, currency, { locale, numerals })}</span></td>
                        <td className="px-3 py-2">
                          {pos.isShortfall ? (
                            <StatusChip tone="danger">{t("shortfall")}</StatusChip>
                          ) : (
                            <Chip tone="ok" marker={false}>
                              {t("healthy")}
                            </Chip>
                          )}
                        </td>
                      </tr>
                      {isExpanded ? (
                        <tr className="border-b border-border/60 bg-muted/30">
                          <td colSpan={7} className="px-3 py-3">
                            <div className="space-y-2 text-caption">
                              <div>
                                <p className="font-medium text-foreground">{t("inflows")}</p>
                                {pos.inflowSources && pos.inflowSources.length > 0 ? (
                                  <ul className="mt-1 space-y-1">
                                    {pos.inflowSources.map((src) => (
                                      <li key={src.receivableId} className="flex justify-between gap-2">
                                        <span>
                                          {src.sourceType} · {src.confidence} ({src.probabilityPct}%)
                                        </span>
                                        <span className="num">
                                          {formatCurrency(src.expectedInflow, currency, { locale, numerals })}
                                        </span>
                                      </li>
                                    ))}
                                  </ul>
                                ) : (
                                  <p className="text-muted-foreground">—</p>
                                )}
                              </div>
                              <div>
                                <p className="font-medium text-foreground">{t("outflows")}</p>
                                {(pos.outflowSources ?? []).length > 0 ? (
                                  <ul className="mt-1 space-y-1">
                                    {(pos.outflowSources ?? []).map((src) => (
                                      <li key={src.payableId} className="flex justify-between gap-2">
                                        <span>
                                          {src.sourceType} · {src.sourceId} · {src.dueDate}
                                        </span>
                                        <span className="num">
                                          {formatCurrency(src.amount, currency, { locale, numerals })}
                                        </span>
                                      </li>
                                    ))}
                                  </ul>
                                ) : weekPayables.length > 0 ? (
                                  <ul className="mt-1 space-y-1">
                                    {weekPayables.map((p) => (
                                      <li key={p.id} className="flex justify-between gap-2">
                                        <span>
                                          {p.sourceType ?? "payable"} · {p.dueDate}
                                        </span>
                                        <span className="num">
                                          {formatCurrency(p.amountBase, currency, { locale, numerals })}
                                        </span>
                                      </li>
                                    ))}
                                  </ul>
                                ) : (
                                  <p className="text-muted-foreground">—</p>
                                )}
                              </div>
                              {pos.isShortfall ? (
                                <div>
                                  <p className="font-medium text-foreground">{t("deficitReasons")}</p>
                                  {(pos.deficitReasons ?? []).length > 0 ? (
                                    <ul className="mt-1 list-disc space-y-1 ps-5 text-warn-900">
                                      {(pos.deficitReasons ?? []).map((reason, idx) => (
                                        <li key={idx}>{reason}</li>
                                      ))}
                                    </ul>
                                  ) : (
                                    <p className="text-muted-foreground">—</p>
                                  )}
                                </div>
                              ) : null}
                              <div>
                                <p className="font-medium text-foreground">{t("conservativeCase")}</p>
                                <p className="mt-1 text-muted-foreground">
                                  {t("conservativeClosing")}: {" "}
                                  <span className="num">
                                    {formatCurrency(pos.conservativeClosingBalance, currency, { locale, numerals })}
                                  </span>
                                  {pos.isConservativeShortfall ? ` · ${t("conservativeShortfall")}` : ""}
                                </p>
                              </div>
                            </div>
                          </td>
                        </tr>
                      ) : null}
                      </Fragment>
                      );
                    })}
                  </tbody>
                </table>
              </div>
              ) : null}
            </Card>

            <CashForecastExtras
              projectId={activeProjectId}
              currency={currency}
              canPlan={canPlan}
            />
          </>
        ) : null}
      </div>
    </>
  );
}
