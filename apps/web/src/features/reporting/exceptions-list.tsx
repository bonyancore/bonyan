"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { Chip } from "@/components/ui/chip";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatDateValue } from "@/lib/format";
import {
  listReportingExceptions,
  acknowledgeReportingException,
  dismissReportingException,
  snoozeReportingException,
  type ReportingException,
} from "./api";

const SEVERITIES = ["", "critical", "high", "medium", "low"] as const;

function sourceHref(e: ReportingException): string | null {
  const t = (e.refType ?? "").toLowerCase();
  if (t.includes("purchase_order")) return `/procurement/purchase-orders/${e.refId}`;
  if (t.includes("supplier_invoice")) return `/procurement/supplier-invoices/${e.refId}`;
  if (t.includes("goods_receipt")) return `/procurement/goods-receipts/${e.refId}`;
  if (t.includes("payment")) return `/procurement/payment-batches/${e.refId}`;
  if (t.includes("project")) return `/projects/${e.refId}`;
  return null;
}

export function ReportingExceptionsList() {
  const t = useTranslations("reporting");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const canAcknowledge = useCan(PERMISSIONS.REPORTING_EXCEPTION_ACKNOWLEDGE);
  const canDismiss = useCan(PERMISSIONS.REPORTING_EXCEPTION_DISMISS);

  const [severityFilter, setSeverityFilter] = useState<string>("");
  const [actionError, setActionError] = useState<string | null>(null);
  const [snoozingId, setSnoozingId] = useState<string | null>(null);
  const [snoozeUntil, setSnoozeUntil] = useState<string>("");
  const [snoozeReason, setSnoozeReason] = useState<string>("");
  const [dismissingId, setDismissingId] = useState<string | null>(null);
  const [dismissReason, setDismissReason] = useState<string>("");
  const [historyId, setHistoryId] = useState<string | null>(null);

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "reporting-exceptions", severityFilter),
    queryFn: ({ signal }) =>
      listReportingExceptions(severityFilter ? { severity: severityFilter } : undefined, signal),
    enabled: Boolean(tenantId),
    staleTime: 30 * 1000,
  });

  const ackMutation = useMutation({
    mutationFn: (e: ReportingException) => acknowledgeReportingException(e.id, e.rowVersion),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "reporting-exceptions") });
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const dismissMutation = useMutation({
    mutationFn: (e: ReportingException) =>
      dismissReportingException(e.id, e.rowVersion, dismissReason || undefined),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "reporting-exceptions") });
      setActionError(null);
      setDismissingId(null);
      setDismissReason("");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const snoozeMutation = useMutation({
    mutationFn: (e: ReportingException) => {
      const until = snoozeUntil || new Date(Date.now() + 7 * 86400000).toISOString().slice(0, 10);
      return snoozeReportingException(e.id, e.rowVersion, until, snoozeReason || undefined);
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "reporting-exceptions") });
      setActionError(null);
      setSnoozingId(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const rows: ReportingException[] = data ?? [];

  const titleOf = (e: ReportingException) =>
    locale === "ar" ? e.titleAr : e.titleEn;

  const busy = ackMutation.isPending || dismissMutation.isPending || snoozeMutation.isPending;

  return (
    <>
      <div className="mb-3 flex flex-wrap items-center gap-2">
        <span className="text-caption text-muted-foreground">{t("severityFilter")}</span>
        {SEVERITIES.map((s) => (
          <Chip
            key={s || "all"}
            tone={severityFilter === s ? "info" : "neutral"}
            marker={false}
            onClick={() => setSeverityFilter(s)}
          >
            {s === "" ? tCommon("all") : s}
          </Chip>
        ))}
      </div>
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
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
        <EmptyState title={t("emptyTitle")} />
      ) : (
        <div className="space-y-2">
          {rows.map((e) => {
            const href = sourceHref(e);
            return (
              <Card key={e.id} className="space-y-2 p-4">
                <div className="flex flex-wrap items-start justify-between gap-2">
                  <p className="text-ui font-medium text-foreground">{titleOf(e)}</p>
                  <Chip
                    tone={e.severity === "critical" ? "danger" : e.severity === "high" ? "warn" : "neutral"}
                    marker={false}
                  >
                    {e.severity}
                  </Chip>
                </div>
                <p className="text-caption text-muted-foreground">
                  {e.category} · {e.state} · {e.ruleCode}
                  {e.measureAmount !== null ? ` · ${e.measureAmount}` : ""}
                </p>
                <p className="text-caption text-muted-foreground">
                  {t("source")}: {e.refType} · {e.refId}
                  {e.workPackageId ? ` · ${e.workPackageId}` : ""}
                </p>
                <p className="text-caption text-muted-foreground">
                  {t("firstSeen")}: {formatDateValue(e.firstSeenAt, { locale })} · {t("lastSeen")}:{" "}
                  {formatDateValue(e.lastSeenAt, { locale })}
                  {e.snoozedUntil ? ` · ${t("snoozedUntil")}: ${e.snoozedUntil}` : ""}
                </p>
                {href ? (
                  <Link href={href} className="text-caption text-info-700 underline">
                    {t("viewSource")}
                  </Link>
                ) : null}
                <div className="flex flex-wrap gap-2">
                  {canAcknowledge && e.state !== "acknowledged" && e.state !== "dismissed" ? (
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={busy}
                      onClick={() => ackMutation.mutate(e)}
                    >
                      {t("acknowledge")}
                    </Button>
                  ) : null}
                  {canDismiss && e.state !== "dismissed" ? (
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={busy}
                      onClick={() => {
                        setDismissingId(e.id);
                        setDismissReason("");
                      }}
                    >
                      {t("dismiss")}
                    </Button>
                  ) : null}
                  {canAcknowledge && e.state !== "dismissed" && e.state !== "snoozed" ? (
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={busy}
                      onClick={() => {
                        setSnoozingId(e.id);
                        const d = new Date(Date.now() + 7 * 86400000);
                        setSnoozeUntil(d.toISOString().slice(0, 10));
                        setSnoozeReason("");
                      }}
                    >
                      {t("snooze")}
                    </Button>
                  ) : null}
                  <Button
                    size="sm"
                    variant="ghost"
                    onClick={() => setHistoryId(historyId === e.id ? null : e.id)}
                  >
                    {t("history")}
                  </Button>
                </div>
                {dismissingId === e.id ? (
                  <div className="space-y-2 rounded-md border border-border p-3">
                    <label className="block text-caption text-muted-foreground">
                      {t("dismissReason")}
                      <input
                        type="text"
                        className="mt-1 w-full rounded border border-border bg-background px-2 py-1 text-ui"
                        value={dismissReason}
                        onChange={(ev) => setDismissReason(ev.target.value)}
                      />
                    </label>
                    <div className="flex gap-2">
                      <Button
                        size="sm"
                        disabled={busy}
                        onClick={() => dismissMutation.mutate(e)}
                      >
                        {tCommon("confirm")}
                      </Button>
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={busy}
                        onClick={() => setDismissingId(null)}
                      >
                        {tCommon("cancel")}
                      </Button>
                    </div>
                  </div>
                ) : null}
                {snoozingId === e.id ? (
                  <div className="space-y-2 rounded-md border border-border p-3">
                    <label className="block text-caption text-muted-foreground">
                      {t("snoozeUntil")}
                      <input
                        type="date"
                        className="mt-1 w-full rounded border border-border bg-background px-2 py-1 text-ui"
                        value={snoozeUntil}
                        onChange={(ev) => setSnoozeUntil(ev.target.value)}
                      />
                    </label>
                    <label className="block text-caption text-muted-foreground">
                      {t("snoozeReason")}
                      <input
                        type="text"
                        className="mt-1 w-full rounded border border-border bg-background px-2 py-1 text-ui"
                        value={snoozeReason}
                        onChange={(ev) => setSnoozeReason(ev.target.value)}
                      />
                    </label>
                    <div className="flex gap-2">
                      <Button
                        size="sm"
                        disabled={busy || !snoozeUntil}
                        onClick={() => snoozeMutation.mutate(e)}
                      >
                        {tCommon("confirm")}
                      </Button>
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={busy}
                        onClick={() => setSnoozingId(null)}
                      >
                        {tCommon("cancel")}
                      </Button>
                    </div>
                  </div>
                ) : null}
                {historyId === e.id ? (
                  <div className="rounded-md border border-border bg-muted/30 p-3 text-caption">
                    <p>
                      {t("resolvedAt")}: {e.resolvedAt ? formatDateValue(e.resolvedAt, { locale }) : "—"}
                    </p>
                    <p>
                      {t("resolvedReason")}: {e.resolvedReason ?? "—"}
                    </p>
                    <p>
                      {t("snoozedUntil")}: {e.snoozedUntil ?? "—"}
                    </p>
                  </div>
                ) : null}
              </Card>
            );
          })}
        </div>
      )}
    </>
  );
}