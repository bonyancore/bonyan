"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  listReportingExceptions,
  acknowledgeReportingException,
  dismissReportingException,
  snoozeReportingException,
  type ReportingException,
} from "./api";

export function ReportingExceptionsList() {
  const t = useTranslations("reporting");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();
  const canAcknowledge = useCan(PERMISSIONS.REPORTING_EXCEPTION_ACKNOWLEDGE);
  const canDismiss = useCan(PERMISSIONS.REPORTING_EXCEPTION_DISMISS);

  const [actionError, setActionError] = useState<string | null>(null);

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "reporting-exceptions"),
    queryFn: ({ signal }) => listReportingExceptions(undefined, signal),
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
    mutationFn: (e: ReportingException) => dismissReportingException(e.id, e.rowVersion),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "reporting-exceptions") });
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const snoozeMutation = useMutation({
    mutationFn: (e: ReportingException) => {
      const days = Number(window.prompt("Snooze for how many days?", "7") ?? "0");
      const until = new Date(Date.now() + (Number.isFinite(days) && days > 0 ? days : 7) * 86400000);
      return snoozeReportingException(e.id, e.rowVersion, until.toISOString().slice(0, 10));
    },
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "reporting-exceptions") });
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const rows: ReportingException[] = data ?? [];

  const titleOf = (e: ReportingException) =>
    locale === "ar" ? e.titleAr : e.titleEn;

  const busy = ackMutation.isPending || dismissMutation.isPending || snoozeMutation.isPending;

  return (
    <>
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
          {rows.map((e) => (
            <Card key={e.id} className="space-y-2 p-4">
              <p className="text-ui font-medium text-foreground">{titleOf(e)}</p>
              <p className="text-caption text-muted-foreground">
                {e.severity} · {e.state} · {e.category} · {e.ruleCode}
              </p>
              <div className="flex gap-2">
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
                    onClick={() => dismissMutation.mutate(e)}
                  >
                    {t("dismiss")}
                  </Button>
                ) : null}
                {canAcknowledge && e.state !== "dismissed" && e.state !== "snoozed" ? (
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={busy}
                    onClick={() => snoozeMutation.mutate(e)}
                  >
                    Snooze
                  </Button>
                ) : null}
              </div>
            </Card>
          ))}
        </div>
      )}
    </>
  );
}
