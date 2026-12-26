"use client";

import * as React from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Plus } from "lucide-react";
import { PageHeader } from "@/components/shell/page-header";
import { Board, type BoardColumnConfig } from "@/components/ui/board";
import { StatusChip } from "@/components/ui/status-chip";
import { EmptyState } from "@/components/ui/empty-state";
import { ErrorState } from "@/components/ui/error-state";
import { BoardSkeleton } from "@/components/ui/skeleton";
import { StatTile } from "@/components/ui/stat-tile";
import { Link } from "@/i18n/navigation";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { listPurchaseRequests, type PurchaseRequestSummary } from "@/features/purchase-requests/api";
import { listRfqs, type RfqDetails } from "@/features/rfqs/api";
import { listPurchaseOrders, type PurchaseOrder } from "@/features/purchase-orders/api";
import { useSuppliers } from "@/features/purchase-orders/queries";
import { formatCurrency } from "@/lib/format";
import {
  stateForPurchaseOrderStatus,
  stateForPurchaseRequestStatus,
  stateForRfqStatus,
} from "@/lib/status-maps";
import type { SemanticState } from "@/lib/status";
import { tenantQueryKey } from "@/features/tenancy";
import { ProcurementNav } from "./procurement-nav";

interface BoardCardItem {
  id: string;
  code: string;
  title: string;
  meta: string;
  href: string;
  statusLabel: string;
  state: SemanticState;
}

function normStatus(value: string | null | undefined): string {
  return (value ?? "").toLowerCase().replace(/_/g, "");
}

export function ProcurementBoard() {
  const t = useTranslations("procurementBoard");
  const tHome = useTranslations("procurementHome");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;
  const { activeProject } = useActiveProject();
  const projectId = activeProject?.id;

  const suppliersQuery = useSuppliers();
  const supplierMap = React.useMemo(() => {
    const map = new Map<string, string>();
    for (const s of suppliersQuery.data?.data ?? []) {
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
        statusLabel: pr.status.replace(/_/g, " "),
        state: stateForPurchaseRequestStatus(pr.status),
      }));

    const rfqCards: BoardCardItem[] = rfqs
      .filter((rfq) => ["draft", "sent", "closed"].includes(normStatus(rfq.status)))
      .map((rfq) => ({
        id: `rfq-${rfq.id}`,
        code: rfq.rfqNumber ?? rfq.id.slice(0, 8),
        title: rfq.title || t("cardRfqTitle"),
        meta: rfq.needByDate ?? rfq.deadlineAt.slice(0, 10),
        href: `/procurement/rfqs/${rfq.id}`,
        statusLabel: rfq.status.replace(/_/g, " "),
        state: stateForRfqStatus(rfq.status),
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
        statusLabel: po.status.replace(/_/g, " "),
        state: stateForPurchaseOrderStatus(po.status),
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

  const totalCounts = React.useMemo(
    () => columns.map((c) => c.items.length),
    [columns],
  );

  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={tHome("title")}
        subtitle={tHome("subtitle")}
        actions={
          <Link
            href="/procurement/purchase-requests/new"
            className="inline-flex h-9 items-center gap-1.5 rounded-md bg-primary px-3 text-ui font-semibold text-primary-foreground transition-colors hover:bg-steel-900 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            <Plus className="size-4" aria-hidden />
            {t("newRequest")}
          </Link>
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

          <Board
            ariaLabel={tHome("title")}
            columns={columns}
            getItemKey={(item) => item.id}
            renderItem={(item) => (
              <Link
                href={item.href}
                className="flex flex-col gap-2 rounded-md bg-card p-3.5 shadow-hair transition-shadow hover:shadow-hover focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
              >
                <div className="flex items-center justify-between gap-2">
                  <span className="num text-xs font-semibold text-ink-700">{item.code}</span>
                  <StatusChip state={item.state}>{item.statusLabel}</StatusChip>
                </div>
                <p className="truncate text-ui font-semibold text-foreground">{item.title}</p>
                <p className="num text-caption text-ink-700">{item.meta}</p>
              </Link>
            )}
          />
        </div>
      )}
    </>
  );
}
