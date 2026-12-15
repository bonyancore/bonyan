"use client";

import { useLocale } from "next-intl";
import { useTranslations } from "next-intl";
import { useQuery } from "@tanstack/react-query";
import { Link } from "@/i18n/navigation";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { listApprovalBacklog } from "./api";
import type { ApprovalBacklogRowDto } from "./types";

export function ApprovalsQueue() {
  const t = useTranslations("approvals");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const numerals = useAuthStore((s) => s.user?.numerals ?? null);
  const canView = useCan(PERMISSIONS.REPORTING_APPROVAL_BACKLOG_VIEW);

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "approval-backlog"),
    queryFn: ({ signal }) => listApprovalBacklog(undefined, signal),
    enabled: Boolean(tenantId) && canView,
    staleTime: 30 * 1000,
  });

  if (!canView) {
    return null;
  }

  const rows: ApprovalBacklogRowDto[] = data ?? [];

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
      <h2 id="approval-queue-heading" className="text-overline font-semibold text-ink-600">
        {t("queueTitle")}
      </h2>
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
                <p className="truncate text-ui font-medium text-foreground">
                  {row.recordType.split(".").pop() ?? row.recordType} · {row.recordId.slice(0, 8)}
                </p>
                <p className="text-caption text-muted-foreground">
                  {row.amount != null ? `${formatNumber(Number(row.amount))} ${row.currency ?? ""}` : "—"}
                  {" · "}
                  {t("waitingHours", { hours: Math.round(Number(row.waitingHours)) })}
                  {row.isOverdue ? ` · ${t("overdue")}` : ""}
                </p>
              </div>
              <Link
                href={`/system/approvals/instances/${row.instanceId}`}
                className="shrink-0 text-ui font-medium text-primary underline-offset-2 hover:underline"
              >
                {t("viewApproval")}
              </Link>
            </Card>
          ))}
        </div>
      )}
    </section>
  );
}
