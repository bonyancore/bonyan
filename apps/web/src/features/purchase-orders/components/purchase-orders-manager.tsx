"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "@/i18n/navigation";
import { useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, Inbox, Plus, ShoppingBag } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { Select } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { formatCurrency } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import type { PurchaseOrder } from "../api";
import { committedTotal, currentVersion, statusCounts } from "../model";
import { usePurchaseOrders } from "../queries";
import {
  PO_STATUSES,
  budgetDecisionLabelKey,
  budgetDecisionTone,
  poOriginLabelKey,
  poStatusLabelKey,
  poStatusTone,
} from "../status";
import { ProcurementNav } from "./procurement-nav";
import { PurchaseOrderCreateForm } from "./purchase-order-create-form";

export function PurchaseOrdersManager() {
  const t = useTranslations("purchaseOrders");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { can, user } = useAuth();
  const router = useRouter();
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();
  const { push } = useToast();
  const qc = useQueryClient();

  const canCreate = can(PERMISSIONS.PROCUREMENT_PO_CREATE);

  const [statusFilter, setStatusFilter] = useState<string>("");
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);

  const query = usePurchaseOrders(activeProjectId ?? undefined, {
    status: statusFilter || undefined,
    page,
    pageSize: 25,
  });
  const orders = useMemo(() => query.data?.data?.items ?? [], [query.data]);
  const totalCount = query.data?.data?.totalCount ?? orders.length;
  const totalPages = Math.max(1, Math.ceil(totalCount / 25));
  const counts = useMemo(() => statusCounts(orders), [orders]);
  const committed = useMemo(() => committedTotal(orders), [orders]);

  const currency = activeProject?.contractCurrency ?? "";

  const openOrder = (order: PurchaseOrder) => {
    router.push(`/procurement/purchase-orders/${order.id}`);
  };

  if (!activeProjectId) {
    return (
      <>
        <ProcurementNav />
        <PageHeader
          title={t("title")}
          subtitle={t("subtitle")}
          breadcrumbs={[
            { label: nav("home"), href: "/dashboard" },
            { label: nav("procurement"), href: "/procurement" },
            { label: t("title") },
          ]}
        />
        <EmptyState
          icon={<ShoppingBag className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  if (creating) {
    return (
      <PurchaseOrderCreateForm
        projectId={activeProjectId}
        currency={currency}
        onCancel={() => setCreating(false)}
        onCreated={(order) => {
          setCreating(false);
          push(t("createdOk"), "ok");
          qc.invalidateQueries();
          router.push(`/procurement/purchase-orders/${order.id}`);
        }}
      />
    );
  }

  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("title") },
        ]}
        actions={
          canCreate ? (
            <Button onClick={() => setCreating(true)}>
              <Plus className="h-4 w-4" />
              {t("newOrder")}
            </Button>
          ) : null
        }
      />

      <div className="space-y-4">
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
          <Card className="p-4">
            <Overline>{t("kpiOpen")}</Overline>
            <p className="num text-h2 font-semibold text-foreground">{counts.draft + counts.pending_approval}</p>
          </Card>
          <Card className="p-4">
            <Overline>{t("poStatusPendingApproval")}</Overline>
            <p className="num text-h2 font-semibold text-foreground">{counts.pending_approval}</p>
          </Card>
          <Card className="p-4">
            <Overline>{t("poStatusIssued")}</Overline>
            <p className="num text-h2 font-semibold text-foreground">{counts.issued}</p>
          </Card>
          <Card className="p-4">
            <Overline>{t("kpiCommitted")}</Overline>
            <p className="num text-h2 font-semibold text-foreground">
              {committed ? formatCurrency(committed.total, committed.currency, { locale, numerals }) : "—"}
            </p>
          </Card>
        </div>

        <div className="flex flex-wrap items-end justify-between gap-3">
          <div className="flex items-end gap-2">
            <label className="text-caption text-muted-foreground" htmlFor="po-status-filter">
              {t("filterStatus")}
            </label>
            <Select
              id="po-status-filter"
              className="h-9 w-44"
              value={statusFilter}
              onChange={(event) => {
                setStatusFilter(event.target.value);
                setPage(1);
              }}
            >
              <option value="">{t("allStatuses")}</option>
              {PO_STATUSES.map((status) => (
                <option key={status} value={status}>
                  {t(poStatusLabelKey(status))}
                </option>
              ))}
            </Select>
          </div>
        </div>

        {query.isLoading ? (
          <div className="space-y-2" role="status" aria-live="polite">
            {[0, 1, 2].map((i) => (
              <Card key={i} className="h-20 animate-pulse" />
            ))}
          </div>
        ) : query.isError ? (
          <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
            <div className="flex items-center gap-2 text-ui text-danger-900">
              <AlertTriangle className="h-4 w-4" />
              <span role="alert">{tErrors(resolveErrorKey(query.error))}</span>
            </div>
            <Button variant="outline" size="sm" onClick={() => query.refetch()}>
              {t("retry")}
            </Button>
          </Card>
        ) : orders.length === 0 ? (
          <EmptyState
            icon={<Inbox className="h-6 w-6" />}
            title={statusFilter ? t("emptyFilteredTitle") : t("emptyTitle")}
            description={statusFilter ? t("emptyFilteredBody") : t("emptyBody")}
            action={
              statusFilter ? (
                <Button variant="outline" size="sm" onClick={() => setStatusFilter("")}>
                  {t("clearFilter")}
                </Button>
              ) : canCreate ? (
                <Button size="sm" onClick={() => setCreating(true)}>
                  <Plus className="h-4 w-4" />
                  {t("newOrder")}
                </Button>
              ) : null
            }
          />
        ) : (
          <>
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full min-w-[720px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("poNumber")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("origin")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("status")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("version")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("total")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("budget")}</th>
                  </tr>
                </thead>
                <tbody>
                  {orders.map((order) => {
                    const ver = currentVersion(order);
                    return (
                      <tr
                        key={order.id}
                        className="cursor-pointer border-b border-border last:border-0 hover:bg-hover"
                        onClick={() => openOrder(order)}
                        tabIndex={0}
                        onKeyDown={(event) => {
                          if (event.key === "Enter" || event.key === " ") {
                            event.preventDefault();
                            openOrder(order);
                          }
                        }}
                      >
                        <td className="px-4 py-3 font-medium text-foreground">{order.poNumber}</td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {t(poOriginLabelKey(order.origin))}
                        </td>
                        <td className="px-4 py-3">
                          <StatusChip tone={poStatusTone(order.status)}>
                            {t(poStatusLabelKey(order.status))}
                          </StatusChip>
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">
                          v{order.currentVersionNo}
                          {order.pendingVersionNo ? ` → v${order.pendingVersionNo}` : ""}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {ver ? formatCurrency(ver.totalAmount, ver.currency, { locale, numerals }) : "—"}
                        </td>
                        <td className="px-4 py-3">
                          {ver ? (
                            <Chip tone={budgetDecisionTone(ver.budgetDecision)}>
                              {t(budgetDecisionLabelKey(ver.budgetDecision))}
                            </Chip>
                          ) : null}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </Card>
          <div className="flex items-center justify-between gap-2 px-1">
            <Button
              variant="outline"
              size="sm"
              disabled={page <= 1 || query.isLoading}
              onClick={() => setPage((p) => Math.max(1, p - 1))}
            >
              {tCommon("previous")}
            </Button>
            <span className="text-caption text-muted-foreground">
              {page} / {totalPages} · {totalCount}
            </span>
            <Button
              variant="outline"
              size="sm"
              disabled={page >= totalPages || query.isLoading}
              onClick={() => setPage((p) => p + 1)}
            >
              {tCommon("next")}
            </Button>
          </div>
          </>
        )}
      </div>
    </>
  );
}
