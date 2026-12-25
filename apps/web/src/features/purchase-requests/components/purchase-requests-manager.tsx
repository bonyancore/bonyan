"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter, useSearchParams } from "next/navigation";
import { AlertTriangle, Inbox, Plus, ClipboardList, ArrowUpDown } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Select } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { useProjectWorkPackages } from "@/features/work-packages/queries";
import { useCostCodeTree } from "@/features/cost-codes/queries";
import { useUserDirectory } from "@/features/users/use-user-directory";
import { formatCurrency, formatDateValue } from "@/lib/format";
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

const PAGE_SIZE = 20;

type SortKey =
  | "prNumber"
  | "status"
  | "priority"
  | "estimatedAmount"
  | "neededByDate";

export function PurchaseRequestsManager() {
  const t = useTranslations("purchaseRequests");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { can, user } = useAuth();
  const router = useRouter();
  const searchParams = useSearchParams();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();
  const { resolveUserName } = useUserDirectory();

  const canCreate = can(PERMISSIONS.PROCUREMENT_PR_CREATE);

  const [statusFilter, setStatusFilter] = useState<string>(
    searchParams.get("status") ?? "",
  );
  const [priorityFilter, setPriorityFilter] = useState<string>(
    searchParams.get("priority") ?? "",
  );
  const [search, setSearch] = useState<string>(searchParams.get("search") ?? "");
  const [fromDate, setFromDate] = useState<string>(searchParams.get("from") ?? "");
  const [toDate, setToDate] = useState<string>(searchParams.get("to") ?? "");
  const [page, setPage] = useState<number>(
    Number(searchParams.get("page") ?? "1") || 1,
  );
  const [sortKey, setSortKey] = useState<SortKey>("prNumber");
  const [sortDir, setSortDir] = useState<"asc" | "desc">("desc");

  const filters = useMemo(
    () => ({
      status: statusFilter || undefined,
      priority: priorityFilter || undefined,
      search: search || undefined,
      fromDate: fromDate || undefined,
      toDate: toDate || undefined,
      page,
      pageSize: PAGE_SIZE,
    }),
    [statusFilter, priorityFilter, search, fromDate, toDate, page],
  );

  const query = usePurchaseRequests(activeProjectId ?? undefined, filters);
  const items = useMemo(() => query.data?.items ?? [], [query.data]);
  const totalCount = query.data?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / PAGE_SIZE));

  const wpQuery = useProjectWorkPackages(activeProjectId ?? undefined);
  const ccQuery = useCostCodeTree();
  const wpNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const wp of wpQuery.data?.data?.items ?? []) {
      map.set(wp.id, wp.code ?? wp.nameEn ?? wp.nameAr ?? wp.id);
    }
    return map;
  }, [wpQuery.data]);
  const ccNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const c of ccQuery.data?.data ?? []) {
      map.set(c.id, c.code ?? c.nameEn ?? c.nameAr ?? c.id);
    }
    return map;
  }, [ccQuery.data]);

  const sortedItems = useMemo(() => {
    const copy = [...items];
    copy.sort((a, b) => {
      const av = a[sortKey as keyof PurchaseRequestSummary];
      const bv = b[sortKey as keyof PurchaseRequestSummary];
      if (av == null && bv == null) return 0;
      if (av == null) return 1;
      if (bv == null) return -1;
      if (typeof av === "number" && typeof bv === "number") {
        return sortDir === "asc" ? av - bv : bv - av;
      }
      return sortDir === "asc"
        ? String(av).localeCompare(String(bv))
        : String(bv).localeCompare(String(av));
    });
    return copy;
  }, [items, sortKey, sortDir]);

  const toggleSort = (key: SortKey) => {
    if (sortKey === key) {
      setSortDir((d) => (d === "asc" ? "desc" : "asc"));
    } else {
      setSortKey(key);
      setSortDir("asc");
    }
  };

  const syncUrl = useCallback(() => {
    const params = new URLSearchParams();
    if (statusFilter) params.set("status", statusFilter);
    if (priorityFilter) params.set("priority", priorityFilter);
    if (search) params.set("search", search);
    if (fromDate) params.set("from", fromDate);
    if (toDate) params.set("to", toDate);
    if (page > 1) params.set("page", String(page));
    const qs = params.toString();
    router.replace(qs ? `?${qs}` : "", { scroll: false });
  }, [statusFilter, priorityFilter, search, fromDate, toDate, page, router]);

  // Sync URL on filter/page changes.
  useEffect(() => {
    syncUrl();
  }, [syncUrl]);

  const openRequest = (item: PurchaseRequestSummary) => {
    router.push(`/procurement/purchase-requests/${item.id}`);
  };

  const clearFilters = () => {
    setStatusFilter("");
    setPriorityFilter("");
    setSearch("");
    setFromDate("");
    setToDate("");
    setPage(1);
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
          icon={<ClipboardList className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  const hasFilters =
    Boolean(statusFilter || priorityFilter || search || fromDate || toDate);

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
            <Button onClick={() => router.push("/procurement/purchase-requests/new")}>
              <Plus className="h-4 w-4" />
              {t("create")}
            </Button>
          ) : null
        }
      />

      <div className="space-y-4">
        <div className="flex flex-wrap items-end gap-3">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="req-search">
              {t("search")}
            </label>
            <input
              id="req-search"
              type="search"
              value={search}
              onChange={(e) => {
                setSearch(e.target.value);
                setPage(1);
              }}
              placeholder={t("searchPlaceholder")}
              className="h-9 rounded border px-2"
            />
          </div>
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="req-status">
              {t("status")}
            </label>
            <Select
              id="req-status"
              className="h-9 w-44"
              value={statusFilter}
              onChange={(e) => {
                setStatusFilter(e.target.value);
                setPage(1);
              }}
            >
              <option value="">{t("allStatuses")}</option>
              {PR_STATUSES.map((status) => (
                <option key={status} value={status}>
                  {t(purchaseRequestStatusLabelKey(status))}
                </option>
              ))}
            </Select>
          </div>
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="req-priority">
              {t("priority")}
            </label>
            <Select
              id="req-priority"
              className="h-9 w-40"
              value={priorityFilter}
              onChange={(e) => {
                setPriorityFilter(e.target.value);
                setPage(1);
              }}
            >
              <option value="">{t("allPriorities")}</option>
              {PURCHASE_REQUEST_PRIORITIES.map((p) => (
                <option key={p} value={p}>
                  {p === "urgent" ? t("priorityUrgent") : t("priorityNormal")}
                </option>
              ))}
            </Select>
          </div>
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="req-from">
              {t("fromDate")}
            </label>
            <input
              id="req-from"
              type="date"
              value={fromDate}
              onChange={(e) => {
                setFromDate(e.target.value);
                setPage(1);
              }}
              className="h-9 rounded border px-2"
            />
          </div>
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="req-to">
              {t("toDate")}
            </label>
            <input
              id="req-to"
              type="date"
              value={toDate}
              onChange={(e) => {
                setToDate(e.target.value);
                setPage(1);
              }}
              className="h-9 rounded border px-2"
            />
          </div>
          {hasFilters ? (
            <Button variant="outline" size="sm" onClick={clearFilters}>
              {t("clearFilter")}
            </Button>
          ) : null}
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
        ) : sortedItems.length === 0 ? (
          <EmptyState
            icon={<Inbox className="h-6 w-6" />}
            title={hasFilters ? t("emptyFilteredTitle") : t("emptyTitle")}
            description={hasFilters ? t("emptyFilteredBody") : t("emptyBody")}
            action={
              hasFilters ? (
                <Button variant="outline" size="sm" onClick={clearFilters}>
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
              <table className="w-full min-w-[1100px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">
                      <button type="button" onClick={() => toggleSort("prNumber")} className="inline-flex items-center gap-1">
                        {t("prNumber")} <ArrowUpDown className="h-3 w-3" />
                      </button>
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("status")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">
                      <button type="button" onClick={() => toggleSort("priority")} className="inline-flex items-center gap-1">
                        {t("priority")} <ArrowUpDown className="h-3 w-3" />
                      </button>
                    </th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("sourceSiteRequest")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("requiredBy")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("requester")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("approvalState")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("workPackage")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("costCode")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("currency")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">
                      <button type="button" onClick={() => toggleSort("estimatedAmount")} className="inline-flex items-center gap-1">
                        {t("estimatedAmount")} <ArrowUpDown className="h-3 w-3" />
                      </button>
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {sortedItems.map((item) => (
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
                      <td className="px-4 py-3 text-muted-foreground">
                        {item.siteRequestId ? (
                          <a
                            href={`/site/requests/${item.siteRequestId}`}
                            className="text-primary hover:underline"
                            onClick={(e) => e.stopPropagation()}
                          >
                            {item.siteRequestId.slice(0, 8)}
                          </a>
                        ) : (
                          "—"
                        )}
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">
                        {item.neededByDate
                          ? formatDateValue(item.neededByDate, { locale, numerals, dateStyle: "short" })
                          : "—"}
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">
                        {item.requestedBy ? resolveUserName(item.requestedBy) : "—"}
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">
                        {item.approvalInstanceId
                          ? item.status === "approved"
                            ? t("approvalApproved")
                            : item.status === "rejected"
                              ? t("approvalRejected")
                              : t("approvalPending")
                          : item.status === "draft"
                            ? t("approvalNotSubmitted")
                            : "—"}
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">
                        {item.workPackageId
                          ? wpNameById.get(item.workPackageId) ?? item.workPackageId.slice(0, 8)
                          : "—"}
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">
                        {item.costCodeId
                          ? ccNameById.get(item.costCodeId) ?? item.costCodeId.slice(0, 8)
                          : "—"}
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
            <div className="flex items-center justify-between gap-3 border-t border-border px-4 py-3">
              <span className="text-caption text-muted-foreground">
                {t("pageInfo", { page, pageSize: PAGE_SIZE, total: totalCount })}
              </span>
              <div className="flex items-center gap-2">
                <Button
                  variant="outline"
                  size="sm"
                  disabled={page <= 1}
                  onClick={() => setPage((p) => Math.max(1, p - 1))}
                >
                  {t("previous")}
                </Button>
                <Button
                  variant="outline"
                  size="sm"
                  disabled={page >= totalPages}
                  onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                >
                  {t("next")}
                </Button>
              </div>
            </div>
          </Card>
        )}
      </div>
    </>
  );
}
