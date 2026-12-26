"use client";

import * as React from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Plus } from "lucide-react";
import { MoneyNav } from "@/components/shell/money-nav";
import { PageHeader } from "@/components/shell/page-header";
import { Board, type BoardColumnConfig } from "@/components/ui/board";
import { Card } from "@/components/ui/card";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { EmptyState } from "@/components/ui/empty-state";
import { ErrorState } from "@/components/ui/error-state";
import { KpiRow } from "@/components/ui/kpi-row";
import { RecordStatus } from "@/components/ui/record-status";
import { BoardSkeleton } from "@/components/ui/skeleton";
import { StatTile } from "@/components/ui/stat-tile";
import { ViewSwitch, usePersistedView } from "@/components/ui/view-switch";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import {
  listAllVariations,
  listPaymentApplicationsPage,
  type PaymentApplicationSummary,
} from "@/features/contracts/api";
import { useReceivables } from "@/features/cash/queries";
import { tenantQueryKey } from "@/features/tenancy";
import { Link } from "@/i18n/navigation";
import { formatCurrency } from "@/lib/format";

const VIEW_OPTIONS = ["board", "list"] as const;

function norm(status: string | null | undefined): string {
  return (status ?? "").toLowerCase().replace(/_/g, "");
}

export function MoneyHub() {
  const t = useTranslations("moneyHub");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;
  const { activeProject } = useActiveProject();
  const projectId = activeProject?.id;

  const [view, setView] = usePersistedView("money-hub", VIEW_OPTIONS, "board");

  const appsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "money-hub-apps", projectId ?? ""),
    queryFn: ({ signal }) =>
      listPaymentApplicationsPage({ projectId, page: 1, pageSize: 50 }, signal),
    enabled: Boolean(tenantId && projectId),
  });

  const receivablesQuery = useReceivables({
    projectId,
    receivedOnly: false,
    pageSize: 50,
  });

  const variationsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "money-hub-variations", projectId ?? ""),
    queryFn: ({ signal }) => listAllVariations({ projectId }, signal),
    enabled: Boolean(tenantId && projectId),
  });

  const variations = React.useMemo(
    () => variationsQuery.data?.items ?? [],
    [variationsQuery.data],
  );
  const pendingVariations = React.useMemo(
    () => variations.filter((v) => norm(v.status) === "submitted"),
    [variations],
  );

  const apps = React.useMemo<PaymentApplicationSummary[]>(
    () => appsQuery.data?.items ?? [],
    [appsQuery.data],
  );

  const currency =
    activeProject?.contractCurrency ?? apps[0]?.currency ?? "SAR";

  const receivablesList = React.useMemo(
    () => receivablesQuery.data ?? [],
    [receivablesQuery.data],
  );

  const awaitingCollection = React.useMemo(
    () =>
      receivablesList
        .filter((r) => !r.received)
        .reduce((sum, r) => sum + (Number(r.amountBase) || 0), 0),
    [receivablesList],
  );

  const certifiedTotal = React.useMemo(
    () =>
      apps
        .filter((a) => norm(a.status) === "certified")
        .reduce((sum, a) => sum + (Number(a.certifiedPayable ?? a.payableAmount ?? a.netAmount ?? a.grossAmount) || 0), 0),
    [apps],
  );

  const columns = React.useMemo<BoardColumnConfig<PaymentApplicationSummary>[]>(() => {
    const draft = apps.filter((a) => norm(a.status) === "draft");
    const review = apps.filter((a) =>
      ["inreview", "pendingreview", "internalreview", "reviewed"].includes(norm(a.status)),
    );
    const submitted = apps.filter((a) =>
      ["submitted", "withclient", "senttoclient"].includes(norm(a.status)),
    );
    const certified = apps.filter((a) => norm(a.status) === "certified");
    const paid = apps.filter((a) => ["paid", "settled", "closed"].includes(norm(a.status)));

    return [
      { id: "draft", title: t("colDraft"), tone: "neutral", items: draft, emptyText: t("emptyColumn") },
      { id: "review", title: t("colReview"), tone: "warn", items: review, emptyText: t("emptyColumn") },
      { id: "submitted", title: t("colWithClient"), tone: "primary", items: submitted, emptyText: t("emptyColumn") },
      { id: "certified", title: t("colCertified"), tone: "info", items: certified, emptyText: t("emptyColumn") },
      { id: "paid", title: t("colPaid"), tone: "ok", items: paid, emptyText: t("emptyColumn") },
    ];
  }, [apps, t]);

  const tableColumns = React.useMemo<DataTableColumn<PaymentApplicationSummary>[]>(
    () => [
      {
        key: "number",
        header: t("colNumber"),
        numeric: true,
        render: (app) => (
          <Link
            href={`/contracts/payment-applications/${app.id}`}
            className="text-primary hover:underline"
          >
            {app.applicationNumber}
          </Link>
        ),
      },
      {
        key: "status",
        header: t("colStatus"),
        render: (app) => <RecordStatus domain="paymentApplication" value={app.status} />,
      },
      {
        key: "amount",
        header: t("colAmount"),
        numeric: true,
        render: (app) => {
          const amount = app.certifiedPayable ?? app.payableAmount ?? app.netAmount ?? app.grossAmount;
          return amount != null
            ? formatCurrency(amount, app.currency, { locale, numerals })
            : "—";
        },
      },
    ],
    [locale, numerals, t],
  );

  return (
    <>
      <MoneyNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <ViewSwitch
              ariaLabel={t("viewLabel")}
              value={view}
              onChange={setView}
              options={[
                { value: "board", label: t("viewBoard") },
                { value: "list", label: t("viewList") },
              ]}
            />
            <Link
              href="/contracts/payment-applications"
              className="inline-flex h-9 items-center gap-1.5 rounded-md bg-primary px-3 text-ui font-semibold text-primary-foreground transition-colors hover:bg-steel-900 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
            >
              <Plus className="size-4" aria-hidden />
              {t("newApplication")}
            </Link>
          </div>
        }
      />

      {!projectId ? (
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      ) : appsQuery.isLoading ? (
        <BoardSkeleton columns={5} />
      ) : appsQuery.isError ? (
        <ErrorState
          title={t("loadErrorTitle")}
          onRetry={() => {
            void appsQuery.refetch();
            void receivablesQuery.refetch();
          }}
        />
      ) : (
        <div className="flex flex-col gap-5">
          <KpiRow>
            <StatTile
              label={t("tileAwaitingCollection")}
              value={formatCurrency(awaitingCollection, currency, { locale, numerals })}
            />
            <StatTile
              label={t("tileCertified")}
              value={formatCurrency(certifiedTotal, currency, { locale, numerals })}
            />
            <StatTile
              label={t("tilePendingVariations")}
              value={
                variationsQuery.data?.pendingExposureAmount != null
                  ? formatCurrency(variationsQuery.data.pendingExposureAmount, currency, { locale, numerals })
                  : String(pendingVariations.length)
              }
            />
            <StatTile
              label={t("tileTotalApps")}
              value={String(apps.length)}
            />
          </KpiRow>

          {view === "list" ? (
            <DataTable
              columns={tableColumns}
              rows={apps}
              getRowKey={(app) => app.id}
              emptyState={<EmptyState title={t("emptyColumn")} />}
            />
          ) : (
            <Board
              ariaLabel={t("title")}
              columns={columns}
              getItemKey={(app) => app.id}
              renderItem={(app) => {
                const amount = app.certifiedPayable ?? app.payableAmount ?? app.netAmount ?? app.grossAmount;
                return (
                  <Link
                    href={`/contracts/payment-applications/${app.id}`}
                    className="flex flex-col gap-2 rounded-md bg-card p-3.5 shadow-hair transition-shadow hover:shadow-hover focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="num text-xs font-semibold text-ink-700">
                        {app.applicationNumber}
                      </span>
                      <RecordStatus domain="paymentApplication" value={app.status} />
                    </div>
                    <p className="num text-caption text-ink-700">
                      {amount != null
                        ? formatCurrency(amount, app.currency, { locale, numerals })
                        : "—"}
                    </p>
                  </Link>
                );
              }}
            />
          )}

          {variations.length > 0 ? (
            <Card className="space-y-3 p-5">
              <div className="flex items-center justify-between">
                <h2 className="text-h2 font-semibold text-foreground">{t("variationsTitle")}</h2>
                <span className="num text-caption text-ink-600">{variations.length}</span>
              </div>
              <ul className="divide-y text-ui">
                {variations.slice(0, 6).map((v) => (
                  <li key={v.id} className="flex flex-wrap items-center justify-between gap-2 py-2.5">
                    <div className="min-w-0">
                      <Link
                        href={`/contracts/variations/${v.id}`}
                        className="num font-medium text-primary hover:underline"
                      >
                        {v.variationNumber}
                      </Link>
                      <span className="ms-2 text-ink-700">{v.title}</span>
                    </div>
                    <div className="flex items-center gap-2">
                      {v.estimatedAmount != null ? (
                        <span className="num text-caption text-ink-700">
                          {formatCurrency(v.estimatedAmount, v.currency, { locale, numerals })}
                        </span>
                      ) : null}
                      <RecordStatus domain="variation" value={v.status} />
                    </div>
                  </li>
                ))}
              </ul>
            </Card>
          ) : null}
        </div>
      )}
    </>
  );
}
