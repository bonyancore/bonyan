"use client";

import { useState } from "react";
import { AlertTriangle, PiggyBank } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { formatCurrency, formatDateValue, formatNumber } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  useContract,
  useContractRetention,
  useContractRetentionLedger,
  useRetentionReleaseAction,
} from "../queries";
import type { RetentionRelease, RetentionStageSummary } from "../api";

const LEDGER_TYPE_KEYS = {
  held: "ledgerTypes.held",
  released: "ledgerTypes.released",
  reversal: "ledgerTypes.reversal",
} as const;

const COLLECTION_STATE_KEYS = {
  outstanding: "collectionStates.outstanding",
  collected: "collectionStates.collected",
} as const;

const RETENTION_STAGE_KEYS = {
  preliminary_handover: "retentionStages.preliminary_handover",
  final_handover: "retentionStages.final_handover",
  after_dlp: "retentionStages.after_dlp",
} as const;

const RELEASE_STATUS_KEYS = {
  requested: "releaseStatuses.requested",
  approved: "releaseStatuses.approved",
  invoiced: "releaseStatuses.invoiced",
  collected: "releaseStatuses.collected",
  rejected: "releaseStatuses.rejected",
  cancelled: "releaseStatuses.cancelled",
} as const;

function useRetentionLabels() {
  const t = useTranslations("contracts");
  return {
    stage: (value: string) => {
      const key = RETENTION_STAGE_KEYS[value as keyof typeof RETENTION_STAGE_KEYS];
      return key ? t(key) : value;
    },
    status: (value: string) => {
      const key = RELEASE_STATUS_KEYS[value as keyof typeof RELEASE_STATUS_KEYS];
      return key ? t(key) : value;
    },
    entryType: (value: string) => {
      const key = LEDGER_TYPE_KEYS[value as keyof typeof LEDGER_TYPE_KEYS];
      return key ? t(key) : value;
    },
    collectionState: (value: string) => {
      const key = COLLECTION_STATE_KEYS[value as keyof typeof COLLECTION_STATE_KEYS];
      return key ? t(key) : value;
    },
  };
}

function MutationError({ error }: { error: unknown }) {
  const tErrors = useTranslations("errors");
  if (!error) return null;
  return (
    <div role="alert" className="text-ui text-danger-900">
      {tErrors(resolveErrorKey(error))}
    </div>
  );
}

function PendingReleaseCard({
  release,
  contractId,
  currency,
  canApprove,
}: {
  release: RetentionRelease;
  contractId: string;
  currency: string;
  canApprove: boolean;
}) {
  const t = useTranslations("contracts");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const decision = useRetentionReleaseAction();
  const { stage: stageLabel, status: statusLabel } = useRetentionLabels();
  const [mode, setMode] = useState<"approve" | "reject" | "cancel" | null>(null);
  const [amount, setAmount] = useState("");
  const [reason, setReason] = useState("");
  const [localError, setLocalError] = useState<string | null>(null);

  const money = (value: number | null | undefined) =>
    value != null ? formatCurrency(value, currency, { locale, numerals }) : "—";

  const toggleMode = (next: "approve" | "reject" | "cancel") => {
    decision.reset();
    setLocalError(null);
    setMode((current) => (current === next ? null : next));
  };

  const run = (action: "approve" | "reject" | "cancel") => {
    setLocalError(null);
    if (action !== "approve" && reason.trim() === "") {
      setLocalError(t("decisionReasonRequired"));
      return;
    }
    const nextAmount = amount.trim() === "" ? null : Number(amount);
    if (action === "approve" && nextAmount !== null && (!Number.isFinite(nextAmount) || nextAmount <= 0)) {
      setLocalError(t("retentionRequestRequired"));
      return;
    }
    decision.mutate(
      {
        contractId,
        releaseId: release.id,
        action,
        approvedAmount: action === "approve" ? nextAmount : null,
        reason: reason.trim() || null,
      },
      {
        onSuccess: () => {
          setMode(null);
          setAmount("");
          setReason("");
        },
      },
    );
  };

  return (
    <div className="rounded border border-border p-3 space-y-2">
      <div className="flex flex-wrap items-start justify-between gap-2">
        <div>
          <div className="text-ui font-medium">{release.releaseNumber}</div>
          <div className="text-caption text-muted-foreground">
            {stageLabel(release.stage)} · {statusLabel(release.status)}
          </div>
        </div>
        <div className="text-ui">
          {t("requestedAmount")}: {money(release.requestedAmount)}
        </div>
      </div>
      <div className="grid gap-1 text-caption text-muted-foreground md:grid-cols-3">
        <div>{t("requestedBy")}: {release.requestedBy}</div>
        <div>{t("requestedAt")}: {formatDateValue(release.requestedAt, { locale, numerals, dateStyle: "medium" })}</div>
        <div>{t("expectedReceiptDate")}: {release.expectedReceiptDate ? formatDateValue(release.expectedReceiptDate, { locale, numerals, dateStyle: "medium" }) : "—"}</div>
      </div>
      {release.note ? <div className="text-caption text-muted-foreground">{t("releaseNoteLabel")}: {release.note}</div> : null}

      {canApprove ? (
        <div className="space-y-2">
          <div className="flex flex-wrap gap-2">
            <Button size="sm" variant="outline" onClick={() => toggleMode("approve")}>
              {t("approveRelease")}
            </Button>
            <Button size="sm" variant="outline" onClick={() => toggleMode("reject")}>
              {t("rejectRelease")}
            </Button>
            <Button size="sm" variant="outline" onClick={() => toggleMode("cancel")}>
              {t("cancelRelease")}
            </Button>
          </div>
          {mode ? (
            <div className="rounded border border-border p-2 space-y-2">
              {mode === "approve" ? (
                <>
                  <div className="text-caption text-muted-foreground">{t("approveReleaseHint")}</div>
                  <input
                    aria-label={t("approvedAmount")}
                    type="number"
                    step="any"
                    placeholder={t("approvedAmountOptional")}
                    className="h-9 w-full rounded border px-2"
                    value={amount}
                    onChange={(e) => setAmount(e.target.value)}
                  />
                </>
              ) : (
                <input
                  aria-label={t("decisionReason")}
                  placeholder={t("decisionReason")}
                  className="h-9 w-full rounded border px-2"
                  value={reason}
                  onChange={(e) => setReason(e.target.value)}
                />
              )}
              {mode === "approve" ? (
                <input
                  aria-label={t("decisionReason")}
                  placeholder={t("decisionReason")}
                  className="h-9 w-full rounded border px-2"
                  value={reason}
                  onChange={(e) => setReason(e.target.value)}
                />
              ) : null}
              <MutationError error={decision.error} />
              {localError ? <div role="alert" className="text-ui text-danger-900">{localError}</div> : null}
              <Button size="sm" onClick={() => run(mode)} disabled={decision.isPending}>
                {mode === "approve" ? t("approveRelease") : mode === "reject" ? t("rejectRelease") : t("cancelRelease")}
              </Button>
            </div>
          ) : null}
        </div>
      ) : null}
    </div>
  );
}

export function RetentionWorkspace({ contractId }: { contractId: string }) {
  const t = useTranslations("contracts");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user, can } = useAuth();
  const numerals = user?.numerals ?? null;
  const router = useRouter();
  const canView = can(PERMISSIONS.CONTRACTS_RETENTION_VIEW);
  const canRequest = can(PERMISSIONS.CONTRACTS_RETENTION_REQUEST_RELEASE);
  const canApprove = can(PERMISSIONS.CONTRACTS_RETENTION_APPROVE_RELEASE);
  const contractQuery = useContract(contractId);
  const retentionQuery = useContractRetention(contractId, canView);
  const ledgerQuery = useContractRetentionLedger(contractId, canView);
  const requestMutation = useRetentionReleaseAction();
  const { stage: stageLabel, status: statusLabel, entryType: entryTypeLabel, collectionState: collectionStateLabel } = useRetentionLabels();
  const [stage, setStage] = useState("");
  const [requestedAmount, setRequestedAmount] = useState("");
  const [note, setNote] = useState("");
  const [localError, setLocalError] = useState<string | null>(null);

  if (!canView) {
    return (
      <Card className="flex items-center gap-2 p-4 text-ui text-danger-900">
        <AlertTriangle className="h-4 w-4" />
        <span role="alert">{tErrors("http.403")}</span>
      </Card>
    );
  }

  if (retentionQuery.isLoading || contractQuery.isLoading) {
    return <Card className="h-40 animate-pulse" />;
  }
  if (retentionQuery.isError || !retentionQuery.data) {
    return (
      <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
        <div className="flex items-center gap-2 text-ui text-danger-900">
          <AlertTriangle className="h-4 w-4" />
          <span role="alert">{tErrors(resolveErrorKey(retentionQuery.error))}</span>
        </div>
      </Card>
    );
  }

  const summary = retentionQuery.data;
  const ledger = ledgerQuery.data ?? summary.ledger ?? [];
  const contract = contractQuery.data;
  const currency = summary.currency;
  const money = (value: number | null | undefined) =>
    value != null ? formatCurrency(value, currency, { locale, numerals }) : "—";
  const date = (value: string | null | undefined) =>
    value ? formatDateValue(value, { locale, numerals, dateStyle: "medium" }) : "—";
  const pct = (value: number | null | undefined) =>
    value != null ? `${formatNumber(value, { locale, numerals, maximumFractionDigits: 2 })}%` : "—";
  const selectedStage = summary.stages.find((item) => item.stage === stage) ?? null;
  const pending = summary.releases.filter((release) => release.status === "requested");

  const submitRequest = () => {
    setLocalError(null);
    const amountValue = Number(requestedAmount);
    if (!stage || requestedAmount.trim() === "" || !Number.isFinite(amountValue) || amountValue <= 0) {
      setLocalError(t("retentionRequestRequired"));
      return;
    }
    requestMutation.mutate(
      {
        contractId,
        action: "request",
        stage,
        requestedAmount: amountValue,
        note: note.trim() || null,
      },
      {
        onSuccess: () => {
          setRequestedAmount("");
          setNote("");
        },
      },
    );
  };

  const conditionsFor = (item: RetentionStageSummary) => {
    const conditions: string[] = [];
    if (item.requiresNoOpenCriticalPunch) {
      conditions.push(`${t("requiresNoOpenCriticalPunch")}: ${t("yes")}`);
    }
    if (item.openCriticalPunch != null) {
      conditions.push(`${t("openCriticalPunch")}: ${formatNumber(item.openCriticalPunch, { locale, numerals })}`);
    }
    if (item.dlpMonthsAfter != null) {
      conditions.push(`${t("dlpMonthsAfter")}: ${formatNumber(item.dlpMonthsAfter, { locale, numerals })}`);
    }
    if (item.handoverCompletedOn) {
      conditions.push(`${t("handoverCompletedOn")}: ${date(item.handoverCompletedOn)}`);
    }
    if (item.dlpEligibleOn) {
      conditions.push(`${t("dlpEligibleOn")}: ${date(item.dlpEligibleOn)}`);
    }
    return conditions;
  };

  return (
    <>
      <PageHeader
        title={t("retentionTitle")}
        subtitle={contract ? `${contract.contractNumber} · ${contract.title}` : summary.projectId}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: t("title"), href: "/contracts" },
          { label: contract?.contractNumber ?? t("contract"), href: `/contracts/${contractId}` },
          { label: t("retentionTitle") },
        ]}
        actions={
          <Button size="sm" variant="outline" onClick={() => router.push(`/contracts/${contractId}`)}>
            {t("backToContract")}
          </Button>
        }
      />

      <div className="grid gap-4 md:grid-cols-4">
        <Card className="p-4">
          <div className="text-caption text-muted-foreground">{t("project")}</div>
          <div className="text-ui">{summary.projectId}</div>
        </Card>
        <Card className="p-4">
          <div className="text-caption text-muted-foreground">{t("totalHeld")}</div>
          <div className="text-ui font-medium">{money(summary.totalHeld)}</div>
        </Card>
        <Card className="p-4">
          <div className="text-caption text-muted-foreground">{t("totalReleased")}</div>
          <div className="text-ui">{money(summary.totalReleased)}</div>
        </Card>
        <Card className="p-4">
          <div className="text-caption text-muted-foreground">{t("currentBalance")}</div>
          <div className="text-ui font-medium">{money(summary.currentBalance)}</div>
        </Card>
      </div>

      <Card className="overflow-hidden">
        <div className="border-b border-border px-4 py-3 text-ui font-medium">{t("retentionLedgerTitle")}</div>
        {ledger.length === 0 ? (
          <EmptyState icon={<PiggyBank className="h-6 w-6" />} title={t("retentionLedgerNoEntries")} description={t("retentionLedgerNoEntriesBody")} />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[900px] border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("ledgerEntryDate")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("ledgerEntryType")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("ledgerApplication")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("ledgerRelease")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("ledgerAmount")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("ledgerBalanceAfter")}</th>
                </tr>
              </thead>
              <tbody>
                {ledger.map((entry) => (
                  <tr key={entry.id} className="border-b border-border last:border-0">
                    <td className="px-4 py-3 text-muted-foreground">{date(entry.entryDate)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{entryTypeLabel(entry.entryType)}</td>
                    <td className="px-4 py-3 break-all font-mono text-caption text-muted-foreground">{entry.applicationId ?? "—"}</td>
                    <td className="px-4 py-3 break-all font-mono text-caption text-muted-foreground">{entry.releaseId ?? "—"}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(entry.amount)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(entry.balanceAfter)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      <Card className="overflow-hidden">
        <div className="border-b border-border px-4 py-3 text-ui font-medium">{t("retentionStagesTitle")}</div>
        {summary.stages.length === 0 ? (
          <EmptyState icon={<PiggyBank className="h-6 w-6" />} title={t("retentionNoStages")} description={t("retentionNoStagesBody")} />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[1100px] border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("retentionStage")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("releasePctOfHeld")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("releasedAmount")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("releasableAmount")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("gateStatus")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("gateConditions")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("activeRelease")}</th>
                </tr>
              </thead>
              <tbody>
                {summary.stages.map((item) => {
                  const conditions = conditionsFor(item);
                  return (
                    <tr key={item.stage} className="border-b border-border last:border-0">
                      <td className="px-4 py-3 font-medium text-foreground">{stageLabel(item.stage)}</td>
                      <td className="px-4 py-3 text-muted-foreground">{pct(item.pct)}</td>
                      <td className="px-4 py-3 text-muted-foreground">{money(item.releasedAmount)}</td>
                      <td className="px-4 py-3 text-muted-foreground">{money(item.releasableAmount)}</td>
                      <td className="px-4 py-3">
                        <div className={item.gateMet ? "text-success-900" : "text-danger-900"}>
                          {item.gateMet ? t("gateMet") : t("gateNotMet")}
                        </div>
                        {!item.gateMet ? (
                          <div className="text-caption text-muted-foreground">{t("holdReasonGateNotMet")}</div>
                        ) : null}
                      </td>
                      <td className="px-4 py-3 text-caption text-muted-foreground">
                        {conditions.length > 0 ? conditions.join(" · ") : "—"}
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">
                        {item.activeReleaseStatus ? statusLabel(item.activeReleaseStatus) : "—"}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
        <div className="border-t border-border px-4 py-2 text-caption text-muted-foreground">{t("retentionGateNote")}</div>
      </Card>

      {canRequest ? (
        <Card className="space-y-3 p-4">
          <div>
            <div className="text-ui font-medium">{t("retentionRequestTitle")}</div>
            <div className="text-caption text-muted-foreground">{t("retentionRequestNote")}</div>
          </div>
          <div className="grid gap-3 md:grid-cols-3">
            <div className="flex flex-col gap-1">
              <label className="text-caption text-muted-foreground" htmlFor="retention-stage">{t("retentionStage")}</label>
              <select
                id="retention-stage"
                className="h-9 rounded border px-2"
                value={stage}
                onChange={(e) => setStage(e.target.value)}
              >
                <option value="">{t("selectPlaceholder")}</option>
                {summary.stages.map((item) => (
                  <option key={item.stage} value={item.stage}>
                    {stageLabel(item.stage)} · {item.gateMet ? t("gateMet") : t("gateNotMet")}
                  </option>
                ))}
              </select>
            </div>
            <div className="flex flex-col gap-1">
              <label className="text-caption text-muted-foreground" htmlFor="retention-amount">{t("requestedAmount")}</label>
              <input
                id="retention-amount"
                type="number"
                step="any"
                className="h-9 rounded border px-2"
                value={requestedAmount}
                onChange={(e) => setRequestedAmount(e.target.value)}
              />
            </div>
            <div className="flex flex-col gap-1">
              <label className="text-caption text-muted-foreground" htmlFor="retention-note">{t("releaseNoteLabel")}</label>
              <input
                id="retention-note"
                className="h-9 rounded border px-2"
                placeholder={t("releaseNotePlaceholder")}
                value={note}
                onChange={(e) => setNote(e.target.value)}
              />
            </div>
          </div>
          {selectedStage ? (
            <div className="text-caption text-muted-foreground">
              {t("releasableAmount")}: {money(selectedStage.releasableAmount)} ·{" "}
              {selectedStage.gateMet ? t("gateMet") : t("gateNotMet")}
              {selectedStage.activeReleaseStatus ? ` · ${t("activeRelease")}: ${statusLabel(selectedStage.activeReleaseStatus)}` : ""}
            </div>
          ) : null}
          <MutationError error={requestMutation.error} />
          {localError ? <div role="alert" className="text-ui text-danger-900">{localError}</div> : null}
          <div>
            <Button size="sm" onClick={submitRequest} disabled={requestMutation.isPending}>
              {t("submitReleaseRequest")}
            </Button>
          </div>
        </Card>
      ) : null}

      <Card className="space-y-3 p-4">
        <div className="text-ui font-medium">{t("pendingReleaseRequestsTitle")}</div>
        {pending.length === 0 ? (
          <EmptyState icon={<PiggyBank className="h-6 w-6" />} title={t("noPendingReleaseRequests")} description={t("noPendingReleaseRequestsBody")} />
        ) : (
          <div className="space-y-3">
            {pending.map((release) => (
              <PendingReleaseCard key={release.id} release={release} contractId={contractId} currency={currency} canApprove={canApprove} />
            ))}
          </div>
        )}
      </Card>

      <Card className="overflow-hidden">
        <div className="border-b border-border px-4 py-3 text-ui font-medium">{t("releaseHistoryTitle")}</div>
        {summary.releases.length === 0 ? (
          <EmptyState icon={<PiggyBank className="h-6 w-6" />} title={t("noReleaseHistory")} description={t("noReleaseHistoryBody")} />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[1560px] border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("releaseNumber")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("retentionStage")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("status")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("requestedAmount")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("approvedAmount")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("requestedBy")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("requestedAt")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("decidedBy")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("decidedAt")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("decisionReason")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("releaseNoteLabel")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("expectedReceiptDate")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("ledgerReceivable")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("collectionState")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("receivedDate")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("receivedAmount")}</th>
                </tr>
              </thead>
              <tbody>
                {summary.releases.map((release) => (
                  <tr key={release.id} className="border-b border-border last:border-0">
                    <td className="px-4 py-3 font-medium text-foreground">{release.releaseNumber}</td>
                    <td className="px-4 py-3 text-muted-foreground">{stageLabel(release.stage)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{statusLabel(release.status)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(release.requestedAmount)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(release.approvedAmount)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{release.requestedBy}</td>
                    <td className="px-4 py-3 text-muted-foreground">{date(release.requestedAt)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{release.decidedBy ?? "—"}</td>
                    <td className="px-4 py-3 text-muted-foreground">{date(release.decidedAt)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{release.decisionReason ?? "—"}</td>
                    <td className="px-4 py-3 text-muted-foreground">{release.note ?? "—"}</td>
                    <td className="px-4 py-3 text-muted-foreground">{date(release.expectedReceiptDate)}</td>
                    <td className="px-4 py-3 break-all font-mono text-caption text-muted-foreground">{release.receivableId ?? "—"}</td>
                    <td className="px-4 py-3 text-muted-foreground">{release.collectionState ? collectionStateLabel(release.collectionState) : "—"}</td>
                    <td className="px-4 py-3 text-muted-foreground">{date(release.receivedDate)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(release.receivedAmountBase)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        <div className="border-t border-border px-4 py-2 text-caption text-muted-foreground">{t("retentionReceivableNote")}</div>
      </Card>
    </>
  );
}
