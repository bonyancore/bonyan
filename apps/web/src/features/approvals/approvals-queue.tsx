"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useQuery } from "@tanstack/react-query";
import { Link } from "@/i18n/navigation";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { listApprovalBacklog } from "./api";
import type { ApprovalBacklogRowDto } from "./types";

export function sourceHrefForApproval(recordType: string, recordId: string): string | null {
  switch (recordType) {
    case "procurement.purchase_order":
      return `/procurement/purchase-orders/${recordId}`;
    case "procurement.purchase_request":
      return `/procurement/purchase-requests/${recordId}`;
    case "procurement.supplier_invoice":
      return `/procurement/supplier-invoices/${recordId}`;
    case "procurement.payment_batch":
      return `/procurement/payment-batches/${recordId}`;
    case "cost.budget":
      return "/cost/budgets";
    default:
      return null;
  }
}

export function ApprovalsQueue() {
  const t = useTranslations("approvals");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const numerals = useAuthStore((s) => s.user?.numerals ?? null);
  const canView = useCan(PERMISSIONS.REPORTING_APPROVAL_BACKLOG_VIEW);
  const [recordTypeFilter, setRecordTypeFilter] = useState("");
  const [overdueOnly, setOverdueOnly] = useState(false);

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "approval-backlog"),
    queryFn: ({ signal }) => listApprovalBacklog(undefined, signal),
    enabled: Boolean(tenantId) && canView,
    staleTime: 30 * 1000,
  });

  const allRows: ApprovalBacklogRowDto[] = useMemo(() => data ?? [], [data]);
  const recordTypes = useMemo(
    () => Array.from(new Set(allRows.map((r) => r.recordType))),
    [allRows],
  );
  const rows = useMemo(() => {
    return allRows.filter((r) => {
      if (recordTypeFilter && r.recordType !== recordTypeFilter) return false;
      if (overdueOnly && !r.isOverdue) return false;
      return true;
    });
  }, [allRows, recordTypeFilter, overdueOnly]);

  if (!canView) {
    return null;
  }

  const formatNumber = (value: number | null) =>
    value == null
      ? "—"
      : new Intl.NumberFormat(locale, {
          minimumFractionDigits: 0,
          maximumFractionDigits: 2,
          numberingSystem: numerals === "arabic" ? "arab" : "latn",
        }).format(value);

  return (
    <section className="space-y-3" aria-labelledby="approval-queue-heading">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 id="approval-queue-heading" className="text-overline font-semibold text-ink-600">
          {t("queueTitle")}
        </h2>
        {allRows.length > 0 ? (
          <div className="flex flex-wrap items-center gap-3">
            <Select
              className="h-8 w-48"
              value={recordTypeFilter}
              onChange={(e) => setRecordTypeFilter(e.target.value)}
              aria-label={t("filterRecordType")}
            >
              <option value="">{t("allRecordTypes")}</option>
              {recordTypes.map((rt) => (
                <option key={rt} value={rt}>
                  {rt.split(".").pop() ?? rt}
                </option>
              ))}
            </Select>
            <label className="flex items-center gap-1.5 text-caption text-foreground">
              <input
                type="checkbox"
                checked={overdueOnly}
                onChange={(e) => setOverdueOnly(e.target.checked)}
              />
              {t("overdueOnly")}
            </label>
          </div>
        ) : null}
      </div>
      {isLoading ? (
        <div className="space-y-2">
          {Array.from({ length: 3 }).map((_, idx) => (
            <Card key={idx} className="h-16 animate-pulse bg-card p-4" />
          ))}
        </div>
      ) : isError ? (
        <InfoBanner
          tone="danger"
          action={
            <Button size="sm" variant="outline" onClick={() => refetch()}>
              {tCommon("retry")}
            </Button>
          }
        >
          {tErrors(resolveErrorKey(error))}
        </InfoBanner>
      ) : rows.length === 0 ? (
        <EmptyState title={t("queueEmpty")} />
      ) : (
        <div className="space-y-2">
          {rows.map((row) => (
            <Card key={row.instanceId} className="flex items-center justify-between gap-3 p-4">
              <div className="min-w-0 space-y-1">
                <div className="flex flex-wrap items-center gap-2">
                  <p className="truncate text-ui font-medium text-foreground">
                    {row.recordType.split(".").pop() ?? row.recordType} · {row.recordId.slice(0, 8)}
                  </p>
                  {row.isOverdue ? (
                    <Chip tone="danger" marker={false}>
                      {t("overdue")}
                    </Chip>
                  ) : null}
                </div>
                <p className="text-caption text-muted-foreground">
                  {row.amount != null ? `${formatNumber(Number(row.amount))} ${row.currency ?? ""}` : "—"}
                  {" · "}
                  {t("waitingHours", { hours: Math.round(Number(row.waitingHours)) })}
                </p>
              </div>
              <div className="flex shrink-0 items-center gap-3">
                {sourceHrefForApproval(row.recordType, row.recordId) ? (
                  <Link
                    href={sourceHrefForApproval(row.recordType, row.recordId)!}
                    className="text-caption font-medium text-muted-foreground underline-offset-2 hover:text-foreground hover:underline"
                  >
                    {t("viewSource")}
                  </Link>
                ) : null}
                <Link
                  href={`/system/approvals/instances/${row.instanceId}`}
                  className="text-ui font-medium text-primary underline-offset-2 hover:underline"
                >
                  {t("viewApproval")}
                </Link>
              </div>
            </Card>
          ))}
        </div>
      )}
    </section>
  );
}
