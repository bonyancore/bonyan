"use client";

import * as React from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { ExternalLink, Plus } from "lucide-react";
import { PageHeader } from "@/components/shell/page-header";
import { Board, type BoardColumnConfig } from "@/components/ui/board";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { Drawer } from "@/components/ui/drawer";
import { EmptyState } from "@/components/ui/empty-state";
import { ErrorState } from "@/components/ui/error-state";
import { FilterChips } from "@/components/ui/filter-chips";
import { RecordStatus, type RecordStatusDomain } from "@/components/ui/record-status";
import { BoardSkeleton } from "@/components/ui/skeleton";
import { StatTile } from "@/components/ui/stat-tile";
import { ViewSwitch, usePersistedView } from "@/components/ui/view-switch";
import { Link } from "@/i18n/navigation";
import { ApprovalBar } from "@/features/approvals/approval-bar";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { listPurchaseRequests, type PurchaseRequestSummary } from "@/features/purchase-requests/api";
import { listRfqs, type RfqDetails } from "@/features/rfqs/api";
import { listPurchaseOrders, type PurchaseOrder } from "@/features/purchase-orders/api";
import { useSuppliers } from "@/features/purchase-orders/queries";
import { formatCurrency } from "@/lib/format";
import { tenantQueryKey } from "@/features/tenancy";
import { ProcurementNav } from "./procurement-nav";

interface BoardCardItem {
  id: string;
  code: string;
  title: string;
  meta: string;
  href: string;
  domain: RecordStatusDomain;
  rawStatus: string;
  approvalInstanceId?: string | null;
}

const VIEW_OPTIONS = ["board", "list"] as const;

function normStatus(value: string | null | undefined): string {
  return (value ?? "").toLowerCase().replace(/_/g, "");
}

export function ProcurementBoard() {
  const t = useTranslations("procurementBoard");
  const tCommon = useTranslations("common");
  const tHome = useTranslations("procurementHome");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;
  const { activeProject } = useActiveProject();
  const projectId = activeProject?.id;

  const [view, setView] = usePersistedView("procurement-board", VIEW_OPTIONS, "board");
  const [stageFilter, setStageFilter] = React.useState("all");
  const [previewItem, setPreviewItem] = React.useState<BoardCardItem | null>(null);

  const suppliersQuery = useSuppliers();
  const supplierMap = React.useMemo(() => {
    const map = new Map<string, string>();
    const suppliers = Array.isArray(suppliersQuery.data?.data) ? suppliersQuery.data.data : [];
    for (const s of suppliers) {
      map.set(s.partyId, locale === "ar" ? (s.nameAr ?? s.nameEn ?? s.partyNo) : (s.nameEn ?? s.nameAr ?? s.partyNo));
    }
    return map;
  }, [suppliersQuery.data, locale]);

  const prsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "procurement-board-prs", projectId ?? ""),
    queryFn: ({ signal }) => listPurchaseRequests(projectId!, { page: 1, pageSize: 50 }, signal),
    enabled: Boolean(tenantId && projectId),
  });

  const rfqsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "procurement-board-rfqs", projectId ?? ""),
    queryFn: ({ signal }) => listRfqs(projectId!, { page: 1, pageSize: 50 }, signal),
    enabled: Boolean(tenantId && projectId),
  });

  const posQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "procurement-board-pos", projectId ?? ""),
    queryFn: ({ signal }) => listPurchaseOrders(projectId!, { page: 1, pageSize: 50 }, signal),
    enabled: Boolean(tenantId && projectId),
  });

  const isLoading = prsQuery.isLoading || rfqsQuery.isLoading || posQuery.isLoading;
  const isError = prsQuery.isError || rfqsQuery.isError || posQuery.isError;

  const columns = React.useMemo<BoardColumnConfig<BoardCardItem>[]>(() => {
    const prs: PurchaseRequestSummary[] = prsQuery.data?.items ?? [];
    const rfqs: RfqDetails[] = rfqsQuery.data?.items ?? [];
    const pos: PurchaseOrder[] = posQuery.data?.data?.items ?? [];

    const requestCards: BoardCardItem[] = prs
      .filter((pr) => ["submitted", "approved"].includes(normStatus(pr.status)))
      .map((pr) => ({
        id: `req-${pr.id}`,
        code: pr.prNumber ?? pr.id.slice(0, 8),
        title: t("cardPrTitle"),
        meta:
          pr.estimatedAmount != null && pr.currency
            ? formatCurrency(pr.estimatedAmount, pr.currency, { locale, numerals })
            : pr.neededByDate ?? "—",
        href: `/procurement/purchase-requests/${pr.id}`,
        domain: "purchaseRequest" as const,
        rawStatus: pr.status,
        approvalInstanceId: pr.approvalInstanceId ?? null,
      }));

    const rfqCards: BoardCardItem[] = rfqs
      .filter((rfq) => ["draft", "sent", "closed"].includes(normStatus(rfq.status)))
      .map((rfq) => ({
        id: `rfq-${rfq.id}`,
        code: rfq.rfqNumber ?? rfq.id.slice(0, 8),
        title: rfq.title || t("cardRfqTitle"),
        meta: rfq.needByDate ?? rfq.deadlineAt.slice(0, 10),
        href: `/procurement/rfqs/${rfq.id}`,
        domain: "rfq" as const,
        rawStatus: rfq.status,
      }));

    const mapPoCard = (po: PurchaseOrder): BoardCardItem => {
      const latest = po.versions.find((v) => v.versionNo === po.currentVersionNo) ?? po.versions[0];
      const supplier = supplierMap.get(po.supplierId) ?? po.supplierId.slice(0, 8);
      return {
        id: `po-${po.id}`,
        code: po.poNumber,
        title: supplier,
        meta: latest
          ? formatCurrency(latest.totalAmount, latest.currency, { locale, numerals })
          : "—",
        href: `/procurement/purchase-orders/${po.id}`,
        domain: "purchaseOrder" as const,
        rawStatus: po.status,
      };
    };

    const approvalCards = pos
      .filter((po) => normStatus(po.status) === "pendingapproval")
      .map((po) => mapPoCard(po));

    const deliveryCards = pos
      .filter((po) => ["issued", "acknowledged", "partlyreceived"].includes(normStatus(po.status)))
      .map((po) => mapPoCard(po));

    const invoiceCards = pos
      .filter((po) => normStatus(po.status) === "received")
      .map((po) => mapPoCard(po));

    return [
      { id: "requests", title: t("colRequests"), tone: "primary", items: requestCards, emptyText: t("emptyColumn") },
      { id: "rfqs", title: t("colRfqs"), tone: "warn", items: rfqCards, emptyText: t("emptyColumn") },
      { id: "approvals", title: t("colApprovals"), tone: "danger", items: approvalCards, emptyText: t("emptyColumn") },
      { id: "delivery", title: t("colDelivery"), tone: "info", items: deliveryCards, emptyText: t("emptyColumn") },
      { id: "invoice", title: t("colInvoice"), tone: "ok", items: invoiceCards, emptyText: t("emptyColumn") },
    ];
  }, [prsQuery.data, rfqsQuery.data, posQuery.data, supplierMap, t, locale, numerals]);

  const totalCounts = React.useMemo(() => columns.map((c) => c.items.length), [columns]);
  const visibleColumns = React.useMemo(
    () => (stageFilter === "all" ? columns : columns.filter((c) => c.id === stageFilter)),
    [columns, stageFilter],
  );
  const flatRows = React.useMemo(
    () => visibleColumns.flatMap((c) => c.items),
    [visibleColumns],
  );

  const tableColumns = React.useMemo<DataTableColumn<BoardCardItem>[]>(
    () => [
      { key: "code", header: t("colCode"), numeric: true, render: (item) => item.code },
      { key: "title", header: t("colTitle"), render: (item) => item.title },
      {
        key: "status",
        header: t("colStatus"),
        render: (item) => <RecordStatus domain={item.domain} value={item.rawStatus} />,
      },
      { key: "meta", header: t("colMeta"), numeric: true, render: (item) => item.meta },
    ],
    [t],
  );

  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={tHome("title")}
        subtitle={tHome("subtitle")}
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
              href="/procurement/purchase-requests/new"
              className="inline-flex h-9 items-center gap-1.5 rounded-md bg-primary px-3 text-ui font-semibold text-primary-foreground transition-colors hover:bg-steel-900 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
            >
              <Plus className="size-4" aria-hidden />
              {t("newRequest")}
            </Link>
          </div>
        }
      />

      {!projectId ? (
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      ) : isLoading ? (
        <BoardSkeleton columns={5} />
      ) : isError ? (
        <ErrorState
          title={t("loadErrorTitle")}
          onRetry={() => {
            void prsQuery.refetch();
            void rfqsQuery.refetch();
            void posQuery.refetch();
          }}
        />
      ) : (
        <div className="flex flex-col gap-5">
          <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
            <StatTile label={t("colRequests")} value={String(totalCounts[0] ?? 0)} />
            <StatTile label={t("colRfqs")} value={String(totalCounts[1] ?? 0)} />
            <StatTile label={t("colApprovals")} value={String(totalCounts[2] ?? 0)} tone="warn" />
            <StatTile label={t("colDelivery")} value={String(totalCounts[3] ?? 0)} />
            <StatTile label={t("colInvoice")} value={String(totalCounts[4] ?? 0)} tone="ok" />
          </div>

          <FilterChips
            value={stageFilter}
            onChange={setStageFilter}
            ariaLabel={tHome("title")}
            items={[
              { id: "all", label: tHome("title"), count: totalCounts.reduce((a, b) => a + b, 0), tone: "neutral" },
              { id: "requests", label: t("colRequests"), count: totalCounts[0] ?? 0, tone: "primary" },
              { id: "rfqs", label: t("colRfqs"), count: totalCounts[1] ?? 0, tone: "warn" },
              { id: "approvals", label: t("colApprovals"), count: totalCounts[2] ?? 0, tone: "purple" },
              { id: "delivery", label: t("colDelivery"), count: totalCounts[3] ?? 0, tone: "info" },
              { id: "invoice", label: t("colInvoice"), count: totalCounts[4] ?? 0, tone: "ok" },
            ]}
          />

          {view === "list" ? (
            <DataTable
              columns={tableColumns}
              rows={flatRows}
              getRowKey={(item) => item.id}
              onRowClick={(item) => setPreviewItem(item)}
              emptyState={<EmptyState title={t("emptyColumn")} />}
            />
          ) : (
            <Board
              ariaLabel={tHome("title")}
              columns={visibleColumns}
              getItemKey={(item) => item.id}
              renderItem={(item) => (
                <button
                  type="button"
                  onClick={() => setPreviewItem(item)}
                  className="flex w-full flex-col gap-2 rounded-md bg-card p-3.5 text-start shadow-hair transition-shadow hover:shadow-hover focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
                >
                  <div className="flex w-full items-center justify-between gap-2">
                    <span className="num text-xs font-semibold text-ink-700">{item.code}</span>
                    <RecordStatus domain={item.domain} value={item.rawStatus} />
                  </div>
                  <p className="truncate text-ui font-semibold text-foreground">{item.title}</p>
                  <p className="num text-caption text-ink-700">{item.meta}</p>
                </button>
              )}
            />
          )}
        </div>
      )}

      <Drawer
        open={Boolean(previewItem)}
        onOpenChange={(open) => {
          if (!open) setPreviewItem(null);
        }}
        title={previewItem?.code ?? ""}
        description={previewItem?.title}
        closeLabel={tCommon("cancel")}
        size="md"
        footer={
          previewItem ? (
            <Link
              href={previewItem.href}
              className="inline-flex h-9 items-center gap-1.5 rounded-md bg-primary px-4 text-ui font-semibold text-primary-foreground transition-colors hover:bg-steel-900"
            >
              <ExternalLink className="size-4" aria-hidden />
              {t("openRecord")}
            </Link>
          ) : null
        }
      >
        {previewItem ? (
          <div className="space-y-4">
            <div className="flex items-center justify-between gap-2">
              <span className="text-caption text-muted-foreground">{t("colStatus")}</span>
              <RecordStatus domain={previewItem.domain} value={previewItem.rawStatus} />
            </div>
            <div className="flex items-center justify-between gap-2">
              <span className="text-caption text-muted-foreground">{t("colTitle")}</span>
              <span className="text-ui font-medium text-foreground">{previewItem.title}</span>
            </div>
            <div className="flex items-center justify-between gap-2">
              <span className="text-caption text-muted-foreground">{t("colMeta")}</span>
              <span className="num text-ui text-foreground">{previewItem.meta}</span>
            </div>
            {previewItem.approvalInstanceId ? (
              <ApprovalBar
                instanceId={previewItem.approvalInstanceId}
                onDecided={() => {
                  void prsQuery.refetch();
                  void rfqsQuery.refetch();
                  void posQuery.refetch();
                }}
              />
            ) : null}
          </div>
        ) : null}
      </Drawer>
    </>
  );
}
