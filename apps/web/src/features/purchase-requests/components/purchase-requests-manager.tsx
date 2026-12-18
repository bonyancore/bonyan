"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "@/i18n/navigation";
import { AlertTriangle, Inbox, Plus, ClipboardList } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Select } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { formatCurrency } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import type { PurchaseRequestSummary } from "../api";
import { usePurchaseRequests } from "../queries";
import {
  PURCHASE_REQUEST_PRIORITIES,
  purchaseRequestStatusLabelKey,
} from "../model";
import { purchaseRequestStatusTone } from "../status";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";

const PR_STATUSES = [
  "draft",
  "submitted",
  "approved",
  "rejected",
  "cancelled",
  "partly_ordered",
  "ordered",
  "partly_delivered",
  "delivered",
  "closed",
] as const;

export function PurchaseRequestsManager() {
  const t = useTranslations("purchaseRequests");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { can, user } = useAuth();
  const router = useRouter();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();

  const canCreate = can(PERMISSIONS.PROCUREMENT_PR_CREATE);

  const [statusFilter, setStatusFilter] = useState<string>("");
  const [priorityFilter, setPriorityFilter] = useState<string>("");

  const filters = useMemo(
    () => ({
      status: statusFilter || undefined,
      priority: priorityFilter || undefined,
    }),
    [statusFilter, priorityFilter],
  );

  const query = usePurchaseRequests(activeProjectId ?? undefined, filters);
  const items = useMemo(() => query.data?.items ?? [], [query.data]);

  const openRequest = (item: PurchaseRequestSummary) => {
    router.push(`/procurement/purchase-requests/${item.id}`);
  };

  if (!activeProjectId) {
    return (
      <>
        <ProcurementNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState
          icon={<ClipboardList className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          canCreate ? (
            <Button onClick={() => router.push("/procurement/purchase-requests/new")}>
              <Plus className="h-4 w-4" />
              {t("create")}
            </Button>
          ) : null
        }
      />

      <div className="space-y-4">
        <div className="flex flex-wrap items-end justify-between gap-3">
          <div className="flex items-end gap-2">
            <label className="text-caption text-muted-foreground" htmlFor="purchase-request-status-filter">
              {t("status")}
            </label>
            <Select
              id="purchase-request-status-filter"
              className="h-9 w-44"
              value={statusFilter}
              onChange={(event) => setStatusFilter(event.target.value)}
            >
              <option value="">{t("allStatuses")}</option>
              {PR_STATUSES.map((status) => (
                <option key={status} value={status}>
                  {t(purchaseRequestStatusLabelKey(status))}
                </option>
              ))}
            </Select>
          </div>
          <div className="flex items-end gap-2">
            <label className="text-caption text-muted-foreground" htmlFor="purchase-request-priority-filter">
              {t("priority")}
            </label>
            <Select
              id="purchase-request-priority-filter"
              className="h-9 w-40"
              value={priorityFilter}
              onChange={(event) => setPriorityFilter(event.target.value)}
            >
              <option value="">{t("allPriorities")}</option>
              {PURCHASE_REQUEST_PRIORITIES.map((p) => (
                <option key={p} value={p}>
                  {p === "urgent" ? t("priorityUrgent") : t("priorityNormal")}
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
        ) : items.length === 0 ? (
          <EmptyState
            icon={<Inbox className="h-6 w-6" />}
            title={statusFilter || priorityFilter ? t("emptyFilteredTitle") : t("emptyTitle")}
            description={statusFilter || priorityFilter ? t("emptyFilteredBody") : t("emptyBody")}
            action={
              statusFilter || priorityFilter ? (
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => {
                    setStatusFilter("");
                    setPriorityFilter("");
                  }}
                >
                  {t("clearFilter")}
                </Button>
              ) : canCreate ? (
                <Button size="sm" onClick={() => router.push("/procurement/purchase-requests/new")}>
                  <Plus className="h-4 w-4" />
                  {t("create")}
                </Button>
              ) : null
            }
          />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full min-w-[720px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("prNumber")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("status")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("priority")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("currency")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("estimatedAmount")}</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map((item) => (
                    <tr
                      key={item.id}
                      className="cursor-pointer border-b border-border last:border-0 hover:bg-hover"
                      onClick={() => openRequest(item)}
                      tabIndex={0}
                      onKeyDown={(event) => {
                        if (event.key === "Enter" || event.key === " ") {
                          event.preventDefault();
                          openRequest(item);
                        }
                      }}
                    >
                      <td className="px-4 py-3 font-medium text-foreground">
                        {item.prNumber ?? item.id.slice(0, 8)}
                      </td>
                      <td className="px-4 py-3">
                        <StatusChip tone={purchaseRequestStatusTone(item.status)}>
                          {t(purchaseRequestStatusLabelKey(item.status))}
                        </StatusChip>
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">
                        {item.priority === "urgent" ? t("priorityUrgent") : t("priorityNormal")}
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">{item.currency ?? "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">
                        {item.estimatedAmount !== null
                          ? formatCurrency(item.estimatedAmount, item.currency ?? "", { locale, numerals })
                          : "—"}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        )}
      </div>
    </>
  );
}
