"use client";

import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useCrumbLabel } from "@/components/shell/crumb-label-context";
import { PageHeader } from "@/components/shell/page-header";
import { Card } from "@/components/ui/card";
import { ErrorState } from "@/components/ui/error-state";
import { Progress } from "@/components/ui/progress";
import { RecordSkeleton } from "@/components/ui/skeleton";
import { StatTile } from "@/components/ui/stat-tile";
import { StatusChip } from "@/components/ui/status-chip";
import { useAuth } from "@/features/auth/auth-provider";
import { useProjectDetails } from "@/features/projects/queries";
import { getTradeScorecardRow } from "@/features/reporting/api";
import { tenantQueryKey } from "@/features/tenancy";
import { Link } from "@/i18n/navigation";
import { formatCurrency } from "@/lib/format";

function statusTone(status: string): "ok" | "warn" | "danger" | "neutral" {
  const s = status.toLowerCase();
  if (["ok", "on_track", "ontrack", "good", "green"].includes(s)) return "ok";
  if (["warn", "warning", "at_risk", "atrisk", "amber", "yellow"].includes(s)) return "warn";
  if (["danger", "critical", "delayed", "over_budget", "red"].includes(s)) return "danger";
  return "neutral";
}

function pctOfBudget(value: number | null | undefined, budget: number | null | undefined): number {
  if (!value || !budget || budget <= 0) return 0;
  return Math.max(0, Math.min(100, (value / budget) * 100));
}

export function TradeDetailView({
  projectId,
  workPackageId,
}: {
  projectId: string;
  workPackageId: string;
}) {
  const t = useTranslations("tradeDetail");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;

  const projectQuery = useProjectDetails(projectId);
  const project = projectQuery.data?.data;
  const currency = project?.contractCurrency ?? "SAR";

  const scorecardQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "trade-scorecard-row", projectId, workPackageId),
    queryFn: ({ signal }) => getTradeScorecardRow(projectId, workPackageId, signal),
    enabled: Boolean(tenantId && projectId && workPackageId),
  });

  const row = scorecardQuery.data;
  const title = row?.nameAr ?? row?.code ?? t("title");
  useCrumbLabel(workPackageId, row?.code ?? row?.nameAr ?? undefined);
  useCrumbLabel(projectId, project?.code ?? undefined);

  if (scorecardQuery.isLoading) {
    return <RecordSkeleton />;
  }

  if (scorecardQuery.isError || !row) {
    return (
      <ErrorState
        title={t("loadErrorTitle")}
        onRetry={() => void scorecardQuery.refetch()}
      />
    );
  }

  const cost = row.cost;
  const budget = cost?.budget ?? null;
  const fmt = (val: number | null | undefined) =>
    val != null ? formatCurrency(val, currency, { locale, numerals }) : "—";

  return (
    <div className="flex flex-col gap-5">
      <PageHeader
        title={title}
        subtitle={[row.code, row.zoneName ?? row.zoneCode].filter(Boolean).join(" · ") || undefined}
        actions={<StatusChip tone={statusTone(row.status)}>{row.status}</StatusChip>}
      />

      {row.statusReasons.length > 0 ? (
        <Card className="p-4">
          <p className="mb-1.5 text-overline font-medium text-ink-600">{t("statusReasons")}</p>
          <ul className="space-y-1 text-caption text-ink-700">
            {row.statusReasons.map((reason) => (
              <li key={reason}>• {reason}</li>
            ))}
          </ul>
        </Card>
      ) : null}

      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <StatTile
          label={t("plannedPct")}
          value={row.plannedPct != null ? `${row.plannedPct.toFixed(1)}%` : "—"}
        />
        <StatTile
          label={t("actualPct")}
          value={row.actualPct != null ? `${row.actualPct.toFixed(1)}%` : "—"}
        />
        <StatTile label={t("budget")} value={fmt(budget)} />
        <StatTile label={t("eac")} value={fmt(cost?.eac)} />
      </div>

      <div className="grid gap-4 lg:grid-cols-3">
        <Card className="space-y-4 p-5 lg:col-span-2">
          <div>
            <h2 className="text-h2 font-semibold text-foreground">{t("spendStatesTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("spendStatesSubtitle")}</p>
          </div>

          <div className="space-y-3.5">
            {(
              [
                { key: "committed", value: cost?.committed },
                { key: "accrued", value: cost?.accrued },
                { key: "invoiced", value: cost?.invoiced },
                { key: "paid", value: cost?.paid },
              ] as const
            ).map(({ key, value }) => (
              <div key={key} className="space-y-1.5">
                <div className="flex items-center justify-between gap-2 text-caption">
                  <span className="font-medium text-ink-700">{t(key)}</span>
                  <span className="num text-foreground">{fmt(value)}</span>
                </div>
                <Progress value={pctOfBudget(value, budget)} />
              </div>
            ))}
          </div>
        </Card>

        <Card className="space-y-4 p-5">
          <h2 className="text-h2 font-semibold text-foreground">{t("earnedValueTitle")}</h2>
          <dl className="divide-y text-ui">
            <div className="flex items-center justify-between py-2.5">
              <dt className="text-ink-700">{t("pv")}</dt>
              <dd className="num font-medium">{fmt(cost?.pv)}</dd>
            </div>
            <div className="flex items-center justify-between py-2.5">
              <dt className="text-ink-700">{t("ev")}</dt>
              <dd className="num font-medium">{fmt(cost?.ev)}</dd>
            </div>
            <div className="flex items-center justify-between py-2.5">
              <dt className="text-ink-700">{t("cpi")}</dt>
              <dd className="num font-medium">{cost?.cpi != null ? cost.cpi.toFixed(2) : "—"}</dd>
            </div>
            <div className="flex items-center justify-between py-2.5">
              <dt className="text-ink-700">{t("spi")}</dt>
              <dd className="num font-medium">{cost?.spi != null ? cost.spi.toFixed(2) : "—"}</dd>
            </div>
            <div className="flex items-center justify-between py-2.5">
              <dt className="text-ink-700">{t("overrun")}</dt>
              <dd className="num font-medium">{fmt(cost?.overrun)}</dd>
            </div>
          </dl>

          <div className="flex flex-wrap gap-2 border-t pt-3 text-caption">
            <Link href="/procurement/purchase-orders" className="text-primary hover:underline">
              {t("linkOrders")}
            </Link>
            <span className="text-ink-600">·</span>
            <Link href="/site/progress" className="text-primary hover:underline">
              {t("linkProgress")}
            </Link>
            <span className="text-ink-600">·</span>
            <Link href="/documents" className="text-primary hover:underline">
              {t("linkDocuments")}
            </Link>
          </div>
        </Card>
      </div>
    </div>
  );
}
