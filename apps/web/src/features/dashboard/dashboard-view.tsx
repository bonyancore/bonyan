"use client";

import { useFormatter, useTranslations } from "next-intl";
import { Money } from "@/components/i18n/money";
import type { Currency } from "@/i18n/formats";
import { Reveal } from "@/components/motion/reveal";
import { PageHeader } from "@/components/shell/page-header";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { CashFlowChart } from "@/features/dashboard/cash-flow-chart";
import { KpiTile } from "@/features/dashboard/kpi-tile";
import { PackageProgress } from "@/features/dashboard/package-progress";
import { useActiveProject } from "@/features/projects/active-project";
import { useProjectDashboard, useTradeScorecard } from "@/features/reporting/queries";
import { resolveErrorKey } from "@/lib/api/errors";

export default function HomePage() {
  const nav = useTranslations("nav");
  const t = useTranslations("dashboard");
  const tErrors = useTranslations("errors");
  const format = useFormatter();
  const { activeProject, activeProjectId } = useActiveProject();

  const dashboardQuery = useProjectDashboard(activeProjectId ?? undefined);
  const scorecardQuery = useTradeScorecard(activeProjectId ?? undefined);

  if (!activeProjectId) {
    return (
      <>
        <PageHeader title={nav("home")} />
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      </>
    );
  }

  if (dashboardQuery.isLoading) {
    return (
      <>
        <PageHeader title={nav("home")} />
        <div className="grid grid-cols-2 gap-4 xl:grid-cols-4">
          {[0, 1, 2, 3].map((i) => (
            <Card key={i} className="h-32 animate-pulse" />
          ))}
        </div>
      </>
    );
  }

  if (dashboardQuery.isError) {
    return (
      <>
        <PageHeader title={nav("home")} />
        <InfoBanner tone="danger">
          {tErrors(resolveErrorKey(dashboardQuery.error))}
        </InfoBanner>
      </>
    );
  }

  const data = dashboardQuery.data!;
  const currency = (data.cost?.currency ?? activeProject?.contractCurrency ?? "EGP") as Currency;
  const contractValue = data.cost?.budget ?? 0;
  const progressActual = data.actualPct ?? 0;
  const progressPlanned = data.plannedPct ?? 0;
  const cashValue = data.cost?.paid ?? 0;
  const approvalsOpen = data.tradesAtRisk;
  const approvalsOverdue = data.tradesLate;

  const packages = (scorecardQuery.data ?? []).map((row) => ({
    name: row.nameAr ?? row.code ?? row.workPackageId,
    actual: (row.actualPct ?? 0) * 100,
    planned: (row.plannedPct ?? 0) * 100,
  }));

  const months: {
    label: string;
    planned: number;
    actual: number | null;
    plannedText: string;
    actualText: string | null;
    description: string;
  }[] = [];

  const points = Math.round((progressActual - progressPlanned) * 100);

  return (
    <>
      <PageHeader title={nav("home")} />

      <div className="grid grid-cols-2 gap-4 xl:grid-cols-4">
        <KpiTile
          order={0}
          label={t("kpi.contract")}
          value={<Money value={contractValue} currency={currency} compact />}
          note={
            <Chip tone="neutral" marker={false}>
              {t("note.variations", {
                percent: format.number(data.cost?.overrun ?? 0, "percent"),
              })}
            </Chip>
          }
          trend={[]}
        />
        <KpiTile
          order={1}
          label={t("kpi.progress")}
          value={
            <span className="num">{format.number(progressActual, "percent")}</span>
          }
          note={<Chip tone="ok">{t("note.ahead", { points })}</Chip>}
          trend={[]}
        />
        <KpiTile
          order={2}
          label={t("kpi.cash")}
          value={<Money value={cashValue} currency={currency} compact />}
          note={
            <Chip tone="neutral" marker={false}>
              {t("note.runway", { weeks: 0 })}
            </Chip>
          }
          trend={[]}
        />
        <KpiTile
          order={3}
          label={t("kpi.approvals")}
          value={<span className="num">{approvalsOpen}</span>}
          note={
            <Chip tone="danger">
              {t("note.overdue", { count: approvalsOverdue })}
            </Chip>
          }
          trend={[]}
        />
      </div>

      <div className="grid gap-4 xl:grid-cols-3">
        <Reveal delay={0.2} className="xl:col-span-2">
          <Card className="flex h-full flex-col gap-5 p-5">
            <div className="flex items-center gap-4">
              <div>
                <Overline className="mb-0.5">{t("cashFlow.title")}</Overline>
                <p className="text-caption text-ink-600">{t("cashFlow.unit")}</p>
              </div>
            </div>
            {months.length === 0 ? (
              <EmptyState title={t("cashFlow.noData")} />
            ) : (
              <CashFlowChart points={months} />
            )}
          </Card>
        </Reveal>
      </div>

      <div className="grid gap-4 xl:grid-cols-2">
        <Reveal delay={0.3}>
          <Card className="flex h-full flex-col gap-5 p-5">
            <Overline className="mb-0">{t("packages.title")}</Overline>
            {packages.length === 0 ? (
              <EmptyState title={t("packages.noData")} />
            ) : (
              <PackageProgress items={packages} plannedLabel={t("packages.planned")} />
            )}
          </Card>
        </Reveal>
        <Reveal delay={0.35}>
          <Card className="flex h-full flex-col gap-5 p-5">
            <Overline className="mb-0">{t("pipeline.title")}</Overline>
            <EmptyState title={t("pipeline.noData")} />
          </Card>
        </Reveal>
      </div>

      <div className="grid gap-4 xl:grid-cols-1">
        <Reveal delay={0.4}>
          <Card className="flex h-full flex-col gap-5 p-5">
            <Overline className="mb-0">{t("needsYou.title")}</Overline>
            <EmptyState title={t("needsYou.noData")} />
          </Card>
        </Reveal>
      </div>
    </>
  );
}