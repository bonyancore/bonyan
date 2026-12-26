"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Camera, TrendingUp } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { CostNav } from "@/features/budgets/components/cost-nav";
import { useActiveProject } from "@/features/projects/active-project";
import { useAllProjectWorkPackages } from "@/features/work-packages/queries";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue, formatNumber } from "@/lib/format";
import {
  useCreateEarnedValueSnapshot,
  useEarnedValue,
  useEarnedValueSCurve,
  useEarnedValueSnapshots,
} from "../queries";
import { EarnedValueInterpretation } from "./earned-value-interpretation";
import { EarnedValueSCurveChart } from "./earned-value-s-curve";
import { EarnedValueSnapshotComparison } from "./earned-value-snapshot-comparison";

export function EarnedValueView() {
  const t = useTranslations("earnedValue");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();
  const { push } = useToast();

  const canView = useCan(PERMISSIONS.COST_BUDGET_VIEW);
  const canViewAmounts = useCan(PERMISSIONS.COST_BUDGET_VIEW_AMOUNTS);
  const canViewWorkPackages = useCan("core.work_package.view");

  const [statusDate, setStatusDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [workPackageId, setWorkPackageId] = useState("");
  const [snapshotError, setSnapshotError] = useState<string | null>(null);

  const wpQuery = useAllProjectWorkPackages(activeProjectId ?? undefined, canViewWorkPackages);
  const evQuery = useEarnedValue(
    activeProjectId ?? undefined,
    statusDate || undefined,
    workPackageId || undefined,
  );
  const sCurveQuery = useEarnedValueSCurve(
    activeProjectId ?? undefined,
    workPackageId || undefined,
  );
  const snapshotsQuery = useEarnedValueSnapshots(
    activeProjectId ?? undefined,
    workPackageId || undefined,
  );
  const snapshotMutation = useCreateEarnedValueSnapshot(
    activeProjectId ?? undefined,
    workPackageId || undefined,
  );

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
        <EmptyState
          icon={<TrendingUp className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  const ev = evQuery.data;
  const currency = ev?.currency ?? activeProject?.contractCurrency ?? "";

  const moneyOrUnavailable = (value: number | null | undefined) => {
    if (value === null || value === undefined) return t("unavailable");
    return formatCurrency(value, currency, { locale, numerals });
  };

  const indexOrUnavailable = (value: number | null | undefined) => {
    if (value === null || value === undefined) return t("unavailable");
    return formatNumber(value, { locale, numerals });
  };

  const pctOrUnavailable = (value: number | null | undefined) => {
    if (value === null || value === undefined) return t("unavailable");
    return `${formatNumber(value, { locale, numerals })}%`;
  };

  return (
    <>
      <CostNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          <Button
            size="sm"
            disabled={snapshotMutation.isPending || !statusDate}
            onClick={() => {
              setSnapshotError(null);
              snapshotMutation.mutate(statusDate, {
                onSuccess: () => push(t("snapshotCreatedOk"), "ok"),
                onError: (err) => setSnapshotError(tErrors(resolveErrorKey(err))),
              });
            }}
          >
            <Camera className="h-4 w-4" aria-hidden />
            {t("captureSnapshot")}
          </Button>
        }
      />

      <div className="space-y-4">
        {snapshotError ? <InfoBanner tone="danger">{snapshotError}</InfoBanner> : null}

        <Card className="flex flex-wrap items-end gap-3 p-4">
          <div>
            <label className="mb-1 block text-caption text-muted-foreground" htmlFor="ev-date">
              {t("statusDate")}
            </label>
            <Input
              id="ev-date"
              type="date"
              className="h-9 w-40"
              value={statusDate}
              onChange={(e) => setStatusDate(e.target.value)}
            />
          </div>

          {canViewWorkPackages ? (
            <div>
              <label className="mb-1 block text-caption text-muted-foreground" htmlFor="ev-wp">
                {t("workPackage")}
              </label>
              <Select
                id="ev-wp"
                className="h-9 w-56"
                value={workPackageId}
                onChange={(e) => setWorkPackageId(e.target.value)}
              >
                <option value="">{t("allWorkPackages")}</option>
                {(wpQuery.data ?? []).map((wp) => (
                  <option key={wp.id} value={wp.id}>
                    {wp.code} — {locale === "ar" ? wp.nameAr : wp.nameEn || wp.nameAr}
                  </option>
                ))}
              </Select>
            </div>
          ) : null}
        </Card>

        {evQuery.isLoading ? (
          <Card className="h-40 animate-pulse" />
        ) : evQuery.isError ? (
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => evQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(evQuery.error))}</InfoBanner>
        ) : ev ? (
          <>
            {!canViewAmounts ? (
              <InfoBanner tone="info">{t("amountsHiddenNotice")}</InfoBanner>
            ) : null}

            {ev.missingInputs.length > 0 ? (
              <InfoBanner tone="warn">
                {t("missingInputsNotice", { inputs: ev.missingInputs.join(", ") })}
              </InfoBanner>
            ) : null}

            <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
              <Card className="p-4">
                <Overline>{t("bac")}</Overline>
                <p className="num text-h2 font-semibold text-foreground">{moneyOrUnavailable(ev.bac)}</p>
              </Card>
              <Card className="p-4">
                <Overline>{t("pv")}</Overline>
                <p className="num text-h2 font-semibold text-foreground">{moneyOrUnavailable(ev.pv)}</p>
              </Card>
              <Card className="p-4">
                <Overline>{t("ev")}</Overline>
                <p className="num text-h2 font-semibold text-foreground">{moneyOrUnavailable(ev.ev)}</p>
              </Card>
              <Card className="p-4">
                <Overline>{t("ac")}</Overline>
                <p className="num text-h2 font-semibold text-foreground">{moneyOrUnavailable(ev.accruedCost)}</p>
              </Card>
              <Card className="p-4">
                <Overline>{t("cv")}</Overline>
                <p className="num text-h2 font-semibold text-foreground">{moneyOrUnavailable(ev.cv)}</p>
              </Card>
              <Card className="p-4">
                <Overline>{t("sv")}</Overline>
                <p className="num text-h2 font-semibold text-foreground">{moneyOrUnavailable(ev.sv)}</p>
              </Card>
              <Card className="p-4">
                <Overline>{t("cpi")}</Overline>
                <p className="num text-h2 font-semibold text-foreground">{indexOrUnavailable(ev.cpi)}</p>
              </Card>
              <Card className="p-4">
                <Overline>{t("spi")}</Overline>
                <p className="num text-h2 font-semibold text-foreground">{indexOrUnavailable(ev.spi)}</p>
              </Card>
            </div>

            <EarnedValueInterpretation
              cpi={ev.cpi}
              spi={ev.spi}
              cv={ev.cv}
              sv={ev.sv}
              formatIndex={indexOrUnavailable}
              formatMoney={moneyOrUnavailable}
            />

            <Card className="grid gap-3 p-4 sm:grid-cols-3">
              <div>
                <Overline>{t("plannedPercent")}</Overline>
                <p className="num text-ui font-medium text-foreground">{pctOrUnavailable(ev.plannedPercent)}</p>
              </div>
              <div>
                <Overline>{t("actualPercent")}</Overline>
                <p className="num text-ui font-medium text-foreground">{pctOrUnavailable(ev.actualPercent)}</p>
              </div>
              <div>
                <Overline>{t("formulaVersion")}</Overline>
                <p className="num text-ui text-muted-foreground">
                  {ev.formulaVersion} · v{ev.budgetVersion}
                </p>
              </div>
            </Card>
          </>
        ) : null}

        <Card className="p-5">
          <EarnedValueSCurveChart
            points={(sCurveQuery.data?.points ?? []).map((pt) => ({
              statusDate: pt.statusDate,
              label: formatDateValue(pt.statusDate, { locale, numerals, dateStyle: "short" }),
              pv: pt.pv,
              ev: pt.ev,
              ac: pt.ac,
            }))}
            formatMoney={(v) => formatCurrency(v, currency, { locale, numerals })}
            formatAxisMoney={(v) =>
              `${formatNumber(v, { locale, numerals })}${currency ? ` ${currency}` : ""}`
            }
            currency={currency}
            formulaVersion={sCurveQuery.data?.formulaVersion}
            loading={sCurveQuery.isLoading}
            error={
              sCurveQuery.isError
                ? tErrors(resolveErrorKey(sCurveQuery.error))
                : undefined
            }
            onRetry={() => sCurveQuery.refetch()}
          />
        </Card>

        <Card className="space-y-3 p-5">
          <Overline>{t("snapshotsTitle")}</Overline>
          {snapshotsQuery.isLoading ? (
            <Card className="h-20 animate-pulse" />
          ) : (snapshotsQuery.data ?? []).length === 0 ? (
            <p className="text-caption text-muted-foreground">{t("noSnapshots")}</p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-start text-ui">
                <thead>
                  <tr className="border-b border-border text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("statusDate")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("ev")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("ac")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("cpi")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("spi")}</th>
                  </tr>
                </thead>
                <tbody>
                  {(snapshotsQuery.data ?? []).map((snap) => (
                    <tr key={snap.id} className="border-b border-border/60 last:border-0">
                      <td className="px-3 py-2 text-foreground"><span className="num">{formatDateValue(snap.statusDate, { locale, numerals })}</span></td>
                      <td className="px-3 py-2"><span className="num">{moneyOrUnavailable(snap.ev)}</span></td>
                      <td className="px-3 py-2"><span className="num">{moneyOrUnavailable(snap.accruedCost)}</span></td>
                      <td className="px-3 py-2"><span className="num">{indexOrUnavailable(snap.cpi)}</span></td>
                      <td className="px-3 py-2"><span className="num">{indexOrUnavailable(snap.spi)}</span></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>

        {(snapshotsQuery.data ?? []).length > 0 ? (
          <EarnedValueSnapshotComparison
            snapshots={snapshotsQuery.data ?? []}
            dateLabel={(statusDate) => formatDateValue(statusDate, { locale, numerals })}
            formatMoney={moneyOrUnavailable}
            formatIndex={indexOrUnavailable}
            formatPercent={pctOrUnavailable}
            formatNumber={(value) =>
              formatNumber(value, { locale, numerals, maximumFractionDigits: 1 })
            }
            pointsSuffix={t("pointsShort")}
          />
        ) : null}
      </div>
    </>
  );
}
