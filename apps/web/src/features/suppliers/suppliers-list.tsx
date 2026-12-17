"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { Button } from "@/components/ui/button";
import { Input, Select } from "@/components/ui/field";
import { useAuthStore } from "@/features/auth/store";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { listSuppliers, changeSupplierStatus, type SupplierSummary } from "./api";

export function SuppliersList() {
  const t = useTranslations("suppliers");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const qc = useQueryClient();

  const [actionError, setActionError] = useState<string | null>(null);
  const [statusFilter, setStatusFilter] = useState<string | undefined>(undefined);
  const [search, setSearch] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");

  const { data, isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "suppliers", statusFilter, appliedSearch),
    queryFn: ({ signal }) => listSuppliers(statusFilter, appliedSearch || undefined, signal),
    enabled: Boolean(tenantId),
    staleTime: 30 * 1000,
  });

  const mutation = useMutation({
    mutationFn: ({ partyId, status }: { partyId: string; status: string }) =>
      changeSupplierStatus(partyId, status),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "suppliers") });
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const rows: SupplierSummary[] = data ?? [];

  const nameOf = (s: SupplierSummary) =>
    locale === "ar" ? s.nameAr ?? s.nameEn ?? s.partyNo : s.nameEn ?? s.nameAr ?? s.partyNo;

  const statusLabel = (status: string) =>
    t.has(`statusLabels.${status}` as never)
      ? t(`statusLabels.${status}` as never)
      : status;

  return (
    <div className="space-y-4">
      {actionError ? (
        <InfoBanner tone="danger">{actionError}</InfoBanner>
      ) : null}

      <div className="flex flex-wrap items-center gap-2">
        <Select
          className="h-9 w-40"
          value={statusFilter ?? ""}
          onChange={(e) => setStatusFilter(e.target.value || undefined)}
          aria-label={tCommon("status")}
        >
          <option value="">{t("allStatuses")}</option>
          <option value="approved">{statusLabel("approved")}</option>
          <option value="on_hold">{statusLabel("on_hold")}</option>
          <option value="blocked">{statusLabel("blocked")}</option>
        </Select>
        <Input
          aria-label={tCommon("search")}
          className="h-9 max-w-xs"
          placeholder={tCommon("search")}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") setAppliedSearch(search);
          }}
        />
        <Button size="sm" variant="outline" onClick={() => setAppliedSearch(search)}>
          {tCommon("search")}
        </Button>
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
        <EmptyState title={t("emptyTitle")} />
      ) : (
        <div className="space-y-2">
          {rows.map((s) => (
            <Card key={s.partyId} className="flex items-center justify-between gap-3 p-4">
              <div className="min-w-0 space-y-1">
                <p className="truncate text-ui font-medium text-foreground">
                  {nameOf(s)}{" "}
                  <span className="text-caption text-muted-foreground">({s.partyNo})</span>
                </p>
                <p className="text-caption text-muted-foreground">
                  {s.partyStatus} · {statusLabel(s.status)}
                </p>
              </div>
              <div className="flex shrink-0 gap-2">
                {s.status !== "approved" ? (
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={mutation.isPending}
                    onClick={() => mutation.mutate({ partyId: s.partyId, status: "approved" })}
                  >
                    {t("approve")}
                  </Button>
                ) : null}
                {s.status !== "on_hold" ? (
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={mutation.isPending}
                    onClick={() => mutation.mutate({ partyId: s.partyId, status: "on_hold" })}
                  >
                    {t("hold")}
                  </Button>
                ) : null}
                {s.status !== "blocked" ? (
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={mutation.isPending}
                    onClick={() => mutation.mutate({ partyId: s.partyId, status: "blocked" })}
                  >
                    {t("block")}
                  </Button>
                ) : null}
              </div>
            </Card>
          ))}
        </div>
      )}
    </div>
  );
}
