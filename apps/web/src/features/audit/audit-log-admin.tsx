"use client";

import { useMemo, useState, type FormEvent } from "react";
import { ShieldCheck } from "lucide-react";
import { useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { Drawer } from "@/components/ui/drawer";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useActiveProject } from "@/features/projects/active-project";
import { useUserDirectory } from "@/features/users/use-user-directory";
import { resolveErrorKey } from "@/lib/api/errors";
import type {
  AuditChainVerifyResultDto,
  AuditLogItemDto,
  AuditSearchFilters,
} from "./api";
import { useAuditLog, useVerifyAuditChain } from "./queries";

export function AuditLogAdmin() {
  const t = useTranslations("audit");
  const tNav = useTranslations("nav");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const { activeProject } = useActiveProject();
  const { users, resolveUserName } = useUserDirectory();
  const canVerify = useCan(PERMISSIONS.AUDIT_VERIFY);

  const [draftUserId, setDraftUserId] = useState("");
  const [draftEntityType, setDraftEntityType] = useState("");
  const [draftEntityId, setDraftEntityId] = useState("");
  const [draftAction, setDraftAction] = useState("");
  const [draftFrom, setDraftFrom] = useState("");
  const [draftTo, setDraftTo] = useState("");

  const [appliedFilters, setAppliedFilters] = useState<AuditSearchFilters>({});
  const [selectedEntry, setSelectedEntry] = useState<AuditLogItemDto | null>(null);
  const [verifyResult, setVerifyResult] = useState<AuditChainVerifyResultDto | null>(null);
  const [verifyError, setVerifyError] = useState<string | null>(null);

  const {
    data,
    isLoading,
    isError,
    error,
    hasNextPage,
    isFetchingNextPage,
    fetchNextPage,
    refetch,
  } = useAuditLog(appliedFilters);

  const verifyChain = useVerifyAuditChain();

  const items = useMemo(
    () => data?.pages.flatMap((p) => p.items) ?? [],
    [data],
  );
  const hasFilters = Object.values(appliedFilters).some(Boolean);

  const handleApplyFilters = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setAppliedFilters({
      userId: draftUserId || undefined,
      entityType: draftEntityType.trim() || undefined,
      entityId: draftEntityId.trim() || undefined,
      action: draftAction.trim() || undefined,
      from: draftFrom || undefined,
      to: draftTo || undefined,
    });
  };

  const handleResetFilters = () => {
    setDraftUserId("");
    setDraftEntityType("");
    setDraftEntityId("");
    setDraftAction("");
    setDraftFrom("");
    setDraftTo("");
    setAppliedFilters({});
  };

  const handleVerify = async () => {
    setVerifyError(null);
    setVerifyResult(null);
    try {
      const res = await verifyChain.mutateAsync({
        from: appliedFilters.from ?? null,
        to: appliedFilters.to ?? null,
      });
      setVerifyResult(res);
    } catch (err) {
      setVerifyError(tErrors(resolveErrorKey(err)));
    }
  };

  const columns: DataTableColumn<AuditLogItemDto>[] = [
    {
      key: "time",
      header: t("colTime"),
      render: (row) => (
        <span className="num text-caption text-muted-foreground">
          {row.at.slice(0, 19).replace("T", " ")}
        </span>
      ),
    },
    {
      key: "actor",
      header: t("colActor"),
      render: (row) =>
        row.userId ? resolveUserName(row.userId) : row.actorType,
    },
    {
      key: "module",
      header: t("colModule"),
      render: (row) => <StatusChip tone="neutral">{row.moduleCode}</StatusChip>,
    },
    {
      key: "entity",
      header: t("colEntity"),
      render: (row) => row.entityType,
    },
    {
      key: "action",
      header: t("colAction"),
      render: (row) => <span className="font-medium">{row.action}</span>,
    },
    {
      key: "reason",
      header: t("colReason"),
      render: (row) => (
        <span className="text-caption text-muted-foreground">
          {row.reason || "—"}
        </span>
      ),
    },
    {
      key: "chain",
      header: t("colChain"),
      render: (row) => (
        <span className="num font-mono text-caption text-muted-foreground">
          #{row.chainSeq} · v{row.hashVersion}
        </span>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="flex items-center gap-1.5 text-caption text-muted-foreground">
          <span>{tNav("system")}</span>
          {activeProject?.code ? (
            <>
              <span>/</span>
              <span className="num font-mono">{activeProject.code}</span>
            </>
          ) : null}
        </div>
        <PageHeader
          title={t("title")}
          subtitle={t("subtitle")}
          action={
            canVerify ? (
              <Button
                variant="outline"
                onClick={handleVerify}
                disabled={verifyChain.isPending}
              >
                <ShieldCheck className="size-4" aria-hidden />
                <span>
                  {verifyChain.isPending ? t("verifying") : t("verifyChain")}
                </span>
              </Button>
            ) : null
          }
        />
      </div>

      {verifyError ? <InfoBanner tone="danger">{verifyError}</InfoBanner> : null}
      {verifyResult ? (
        <InfoBanner tone={verifyResult.ok ? "ok" : "danger"}>
          {verifyResult.ok
            ? t("verifyOk", { count: verifyResult.checkedCount })
            : t("verifyBroken", {
                id: verifyResult.firstBrokenId ?? "—",
                reason: verifyResult.failureReason ?? "—",
              })}
        </InfoBanner>
      ) : null}

      <Card className="p-4">
        <form
          onSubmit={handleApplyFilters}
          className="grid grid-cols-1 items-end gap-3 sm:grid-cols-2 lg:grid-cols-8"
        >
          <Field id="audit-user" label={t("filterUser")}>
            <Select
              id="audit-user"
              value={draftUserId}
              onChange={(e) => setDraftUserId(e.target.value)}
            >
              <option value="">—</option>
              {users.map((u) => (
                <option key={u.id} value={u.id}>
                  {u.displayName ?? u.email ?? u.id}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="audit-entity" label={t("filterEntityType")}>
            <Input
              id="audit-entity"
              value={draftEntityType}
              onChange={(e) => setDraftEntityType(e.target.value)}
            />
          </Field>
          <Field id="audit-resource" label={t("filterResource")}>
            <Input
              id="audit-resource"
              value={draftEntityId}
              onChange={(e) => setDraftEntityId(e.target.value)}
              placeholder="entity id"
            />
          </Field>
          <Field id="audit-action" label={t("filterAction")}>
            <Input
              id="audit-action"
              value={draftAction}
              onChange={(e) => setDraftAction(e.target.value)}
            />
          </Field>
          <Field id="audit-from" label={t("filterFrom")}>
            <Input
              id="audit-from"
              type="date"
              className="num"
              value={draftFrom}
              onChange={(e) => setDraftFrom(e.target.value)}
            />
          </Field>
          <Field id="audit-to" label={t("filterTo")}>
            <Input
              id="audit-to"
              type="date"
              className="num"
              value={draftTo}
              onChange={(e) => setDraftTo(e.target.value)}
            />
          </Field>
          <div className="flex items-center gap-2">
            <Button type="submit">{t("applyFilters")}</Button>
            <Button variant="ghost" onClick={handleResetFilters}>
              {t("resetFilters")}
            </Button>
          </div>
        </form>
      </Card>

      {isError ? (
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
      ) : (
        <div className="space-y-4">
          <DataTable
            columns={columns}
            rows={items}
            getRowKey={(r) => r.id}
            loading={isLoading}
            onRowClick={(r) => setSelectedEntry(r)}
            emptyState={
              <EmptyState
                title={t("emptyTitle")}
                description={t("emptyDescription")}
                nextStep={
                  hasFilters
                    ? { label: t("resetFilters"), onClick: handleResetFilters }
                    : undefined
                }
              />
            }
          />
          {hasNextPage ? (
            <div className="flex justify-center">
              <Button
                variant="outline"
                onClick={() => fetchNextPage()}
                disabled={isFetchingNextPage}
              >
                {t("loadMore")}
              </Button>
            </div>
          ) : null}
        </div>
      )}

      <Drawer
        open={Boolean(selectedEntry)}
        onOpenChange={(open) => {
          if (!open) setSelectedEntry(null);
        }}
        title={t("drawerTitle")}
        description={
          selectedEntry
            ? `${selectedEntry.moduleCode} · ${selectedEntry.entityType} · ${selectedEntry.action}`
            : undefined
        }
        closeLabel={tCommon("cancel")}
        size="lg"
      >
        {selectedEntry ? (
          <div className="space-y-5">
            {selectedEntry.changedFields && selectedEntry.changedFields.length > 0 ? (
              <div>
                <div className="text-overline text-ink-600">{t("changedFields")}</div>
                <div className="mt-1.5 flex flex-wrap gap-1.5">
                  {selectedEntry.changedFields.map((field) => (
                    <StatusChip key={field} tone="primary">
                      {field}
                    </StatusChip>
                  ))}
                </div>
              </div>
            ) : null}

            <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
              <div>
                <div className="text-overline text-ink-600">{t("beforeLabel")}</div>
                <pre className="mt-1 max-h-60 overflow-auto rounded-md border border-border bg-sand-100/70 p-3 text-caption text-foreground">
                  {selectedEntry.before ?? "—"}
                </pre>
              </div>
              <div>
                <div className="text-overline text-ink-600">{t("afterLabel")}</div>
                <pre className="mt-1 max-h-60 overflow-auto rounded-md border border-border bg-sand-100/70 p-3 text-caption text-foreground">
                  {selectedEntry.after ?? "—"}
                </pre>
              </div>
            </div>

            <Card className="space-y-2 bg-sand-100/50 p-4 text-caption">
              <div className="text-overline text-ink-600">{t("metadataLabel")}</div>
              <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
                <div>
                  {t("chainSeqLabel")}:{" "}
                  <span className="num font-mono">{selectedEntry.chainSeq}</span>
                </div>
                <div>
                  {t("ipLabel")}:{" "}
                  <span className="num font-mono">{selectedEntry.ip ?? "—"}</span>
                </div>
                <div>
                  {t("correlationLabel")}:{" "}
                  <span className="num font-mono">
                    {selectedEntry.correlationId ?? "—"}
                  </span>
                </div>
                <div>
                  {t("userAgentLabel")}:{" "}
                  <span className="break-all">{selectedEntry.userAgent ?? "—"}</span>
                </div>
              </div>
            </Card>
          </div>
        ) : null}
      </Drawer>
    </div>
  );
}
