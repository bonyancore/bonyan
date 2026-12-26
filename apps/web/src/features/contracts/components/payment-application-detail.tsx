"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { AlertTriangle, FileText } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { KpiRow } from "@/components/ui/kpi-row";
import { RecordStatus } from "@/components/ui/record-status";
import { StatTile } from "@/components/ui/stat-tile";
import { WorkflowStepper, type WorkflowStep } from "@/components/ui/workflow-stepper";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { formatCurrency, formatDateValue, formatNumber } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import type { PaymentApplicationDetail as PaymentApplicationDetailDto } from "../api";
import { RecordHistoryLink } from "@/features/audit/record-history-link";
import { RevenueJourney } from "./revenue-journey";
import {
  useBoqItems,
  useContract,
  usePaymentApplication,
  usePaymentApplicationHistory,
  usePaymentApplicationReadiness,
  useUpdatePaymentApplicationHeader,
  useReplacePaymentApplicationDeductions,
  useRecalculatePaymentApplication,
  usePaymentApplicationAction,
  useRecordPaymentApplicationCertification,
} from "../queries";

const DEDUCTION_TYPES = [
  "penalty",
  "client_supplied_material",
  "insurance",
  "stamp_duty",
  "withholding",
  "back_charge_client",
  "other",
] as const;

const SUBMISSION_CHANNELS = ["portal", "pdf", "excel", "hand"] as const;

const DIFFERENCE_SCOPES = ["line", "variation", "advance", "retention", "deduction", "vat", "other"] as const;

const DIFFERENCE_REASONS = [
  "quantity_not_accepted",
  "rate_dispute",
  "work_not_inspected",
  "missing_documents",
  "variation_not_accepted",
  "arithmetic_correction",
  "deduction_added",
  "other",
] as const;

const DISPUTE_STATUSES = ["accepted", "disputed", "resolved", "written_off"] as const;

const HISTORY_ACTION_KEYS = {
  created: "historyActions.created",
  review_requested: "historyActions.review_requested",
  review_approved: "historyActions.review_approved",
  review_rejected: "historyActions.review_rejected",
  submitted: "historyActions.submitted",
  returned: "historyActions.returned",
  revised: "historyActions.revised",
  cancelled: "historyActions.cancelled",
  certified: "historyActions.certified",
  other: "historyActions.other",
} as const;

const COLLECTION_STATE_KEYS = {
  outstanding: "collectionStates.outstanding",
  partially_collected: "collectionStates.partially_collected",
  collected: "collectionStates.collected",
} as const;

const FROZEN_STATUSES = new Set([
  "submitted",
  "certified",
  "invoiced",
  "partially_collected",
  "collected",
]);

type DeductionRow = {
  key: string;
  deductionType: string;
  description: string;
  amount: string;
};

type DifferenceRow = {
  key: string;
  scope: string;
  applicationLineId: string;
  submittedAmount: string;
  certifiedAmount: string;
  reasonCode: string;
  explanation: string;
  disputeStatus: string;
};

function ErrorLine({ error }: { error: unknown }) {
  const tErrors = useTranslations("errors");
  if (!error) return null;
  return (
    <div className="flex items-center gap-2 text-ui text-danger-900" role="alert">
      <AlertTriangle className="h-4 w-4" />
      <span>{tErrors(resolveErrorKey(error))}</span>
    </div>
  );
}

function DraftPanel({ app, canUpdate }: { app: PaymentApplicationDetailDto; canUpdate: boolean }) {
  const t = useTranslations("contracts");
  const readinessQuery = usePaymentApplicationReadiness(app.id);
  const updateHeaderMutation = useUpdatePaymentApplicationHeader();
  const replaceDeductionsMutation = useReplacePaymentApplicationDeductions();
  const recalcMutation = useRecalculatePaymentApplication();
  const actionMutation = usePaymentApplicationAction();
  const [headerDate, setHeaderDate] = useState(app.expectedCertificationDate ?? "");
  const [headerChannel, setHeaderChannel] = useState(app.submissionChannel ?? "");
  const [ackOverBoq, setAckOverBoq] = useState(app.isOverBoqAcknowledged);
  const [deductionRows, setDeductionRows] = useState<DeductionRow[]>(() =>
    (app.deductions ?? []).map((d) => ({
      key: d.id,
      deductionType: d.deductionType,
      description: d.description,
      amount: d.amount != null ? String(d.amount) : "",
    })),
  );
  const [rowSeq, setRowSeq] = useState(0);
  const [reviewNote, setReviewNote] = useState("");
  const [cancelReason, setCancelReason] = useState("");
  const [localError, setLocalError] = useState<string | null>(null);

  const readiness = readinessQuery.data;

  const updateRow = (key: string, patch: Partial<DeductionRow>) => {
    setDeductionRows((rows) => rows.map((row) => (row.key === key ? { ...row, ...patch } : row)));
  };

  const addRow = () => {
    setRowSeq((n) => n + 1);
    setDeductionRows((rows) => [
      ...rows,
      { key: `new-${rowSeq}`, deductionType: "penalty", description: "", amount: "" },
    ]);
  };

  const saveHeader = () => {
    setLocalError(null);
    updateHeaderMutation.mutate({
      id: app.id,
      ifMatch: String(app.rowVersion),
      body: {
        expectedCertificationDate: headerDate || null,
        submissionChannel: headerChannel || null,
        acknowledgeOverBoq: ackOverBoq,
      },
    });
  };

  const saveDeductions = () => {
    setLocalError(null);
    for (const row of deductionRows) {
      if (!row.description.trim() || !(Number(row.amount) > 0)) {
        setLocalError(t("invalidDeductionRow"));
        return;
      }
    }
    replaceDeductionsMutation.mutate({
      id: app.id,
      ifMatch: String(app.rowVersion),
      deductions: deductionRows.map((row) => ({
        deductionType: row.deductionType,
        description: row.description.trim(),
        amount: Number(row.amount),
      })),
    });
  };

  const requestReview = () => {
    setLocalError(null);
    actionMutation.mutate({ id: app.id, action: "requestReview", comment: reviewNote || null });
  };

  const cancelApplication = () => {
    setLocalError(null);
    actionMutation.mutate({ id: app.id, action: "cancel", reason: cancelReason.trim() || null });
  };

  return (
    <Card className="space-y-4 p-4">
      <div className="text-ui font-medium">{t("draftApplication")}</div>

      <div>
        <div className="mb-1 text-caption text-muted-foreground">{t("readinessTitle")}</div>
        {readinessQuery.isLoading ? (
          <div className="text-ui text-muted-foreground">{t("readinessLoading")}</div>
        ) : readinessQuery.isError ? (
          <ErrorLine error={readinessQuery.error} />
        ) : readiness ? (
          <div className="space-y-1 text-ui">
            {readiness.unverifiedLineIds.length > 0 ? (
              <div className="text-danger-900">
                {t("readinessUnverifiedLines", { count: readiness.unverifiedLineIds.length })}
              </div>
            ) : null}
            {readiness.overBoqLineIds.length > 0 ? (
              <>
                <div className="text-danger-900">
                  {t("readinessOverBoqLines", { count: readiness.overBoqLineIds.length })}
                </div>
                <div className="text-caption text-muted-foreground">
                  {readiness.isOverBoqAcknowledged
                    ? t("readinessOverBoqAcknowledged")
                    : t("readinessOverBoqNotAcknowledged")}
                </div>
              </>
            ) : null}
            <div className="text-muted-foreground">
              {readiness.isReadyForReview ? t("readinessReady") : t("readinessNotReady")}
            </div>
          </div>
        ) : null}
      </div>

      {canUpdate ? (
        <>
          <div className="grid gap-3 border-t border-border pt-4 md:grid-cols-3">
            <div className="flex flex-col gap-1">
              <label className="text-caption text-muted-foreground" htmlFor="payment-app-expected-date">
                {t("expectedCertificationDate")}
              </label>
              <input
                id="payment-app-expected-date"
                type="date"
                className="h-9 rounded border px-2"
                value={headerDate}
                onChange={(e) => setHeaderDate(e.target.value)}
              />
            </div>
            <div className="flex flex-col gap-1">
              <label className="text-caption text-muted-foreground" htmlFor="payment-app-channel">
                {t("submissionChannel")}
              </label>
              <select
                id="payment-app-channel"
                className="h-9 rounded border px-2"
                value={headerChannel}
                onChange={(e) => setHeaderChannel(e.target.value)}
              >
                <option value="">—</option>
                {SUBMISSION_CHANNELS.map((channel) => (
                  <option key={channel} value={channel}>
                    {t(`submissionChannels.${channel}`)}
                  </option>
                ))}
              </select>
            </div>
            <div className="flex items-end gap-2">
              <input
                id="payment-app-ack-over-boq"
                type="checkbox"
                checked={ackOverBoq}
                onChange={(e) => setAckOverBoq(e.target.checked)}
              />
              <label className="text-ui" htmlFor="payment-app-ack-over-boq">
                {t("acknowledgeOverBoq")}
              </label>
            </div>
          </div>
          <div>
            <Button size="sm" onClick={saveHeader} disabled={updateHeaderMutation.isPending}>
              {t("saveHeader")}
            </Button>
          </div>
          <ErrorLine error={updateHeaderMutation.error} />

          <div className="space-y-2 border-t border-border pt-4">
            <div className="text-caption text-muted-foreground">{t("deductionsEditorNote")}</div>
            {deductionRows.map((row) => (
              <div key={row.key} className="grid gap-2 md:grid-cols-[180px_1fr_140px_auto]">
                <select
                  aria-label={t("deductionType")}
                  className="h-9 rounded border px-2"
                  value={row.deductionType}
                  onChange={(e) => updateRow(row.key, { deductionType: e.target.value })}
                >
                  {DEDUCTION_TYPES.map((type) => (
                    <option key={type} value={type}>
                      {t(`deductionTypes.${type}`)}
                    </option>
                  ))}
                </select>
                <input
                  aria-label={t("description")}
                  className="h-9 rounded border px-2"
                  value={row.description}
                  onChange={(e) => updateRow(row.key, { description: e.target.value })}
                />
                <input
                  aria-label={t("deductionAmount")}
                  type="number"
                  className="h-9 rounded border px-2"
                  value={row.amount}
                  onChange={(e) => updateRow(row.key, { amount: e.target.value })}
                />
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => setDeductionRows((rows) => rows.filter((item) => item.key !== row.key))}
                >
                  {t("remove")}
                </Button>
              </div>
            ))}
            <Button size="sm" variant="outline" onClick={addRow}>
              {t("addDeduction")}
            </Button>
            <div>
              <Button size="sm" onClick={saveDeductions} disabled={replaceDeductionsMutation.isPending}>
                {t("saveDeductions")}
              </Button>
            </div>
            <ErrorLine error={replaceDeductionsMutation.error} />
          </div>

          <div className="space-y-2 border-t border-border pt-4">
            <div className="flex flex-wrap gap-2">
              <Button
                size="sm"
                variant="outline"
                onClick={() => recalcMutation.mutate({ id: app.id, ifMatch: String(app.rowVersion) })}
                disabled={recalcMutation.isPending}
              >
                {t("recalculate")}
              </Button>
              <Button
                size="sm"
                onClick={requestReview}
                disabled={actionMutation.isPending || readiness?.isReadyForReview === false}
              >
                {t("requestReview")}
              </Button>
            </div>
            <div className="flex flex-col gap-1">
              <label className="text-caption text-muted-foreground" htmlFor="payment-app-review-note">
                {t("reviewComment")}
              </label>
              <input
                id="payment-app-review-note"
                className="h-9 rounded border px-2"
                value={reviewNote}
                onChange={(e) => setReviewNote(e.target.value)}
              />
            </div>
            <ErrorLine error={recalcMutation.error} />
            <ErrorLine error={actionMutation.error} />
          </div>

          <div className="grid gap-2 border-t border-border pt-4 md:grid-cols-[1fr_auto] md:items-end">
            <div className="flex flex-col gap-1">
              <label className="text-caption text-muted-foreground" htmlFor="payment-app-cancel-reason">
                {t("cancelReason")}
              </label>
              <input
                id="payment-app-cancel-reason"
                className="h-9 rounded border px-2"
                value={cancelReason}
                onChange={(e) => setCancelReason(e.target.value)}
              />
            </div>
            <Button size="sm" variant="outline" onClick={cancelApplication} disabled={actionMutation.isPending}>
              {t("cancelApplication")}
            </Button>
          </div>
        </>
      ) : (
        <div className="text-caption text-muted-foreground">{t("draftReadOnlyNote")}</div>
      )}

      {localError ? (
        <div role="alert" className="text-ui text-danger-900">
          {localError}
        </div>
      ) : null}
    </Card>
  );
}

function CertificationPanel({
  app,
  lineOptions,
}: {
  app: PaymentApplicationDetailDto;
  lineOptions: { id: string; label: string }[];
}) {
  const t = useTranslations("contracts");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const recordMutation = useRecordPaymentApplicationCertification();
  const [certifiedDate, setCertifiedDate] = useState("");
  const [receivedDate, setReceivedDate] = useState("");
  const [externalRef, setExternalRef] = useState("");
  const [workTotal, setWorkTotal] = useState(app.periodWorkTotal != null ? String(app.periodWorkTotal) : "");
  const [variationTotal, setVariationTotal] = useState(app.variationTotal != null ? String(app.variationTotal) : "");
  const [gross, setGross] = useState(app.grossAmount != null ? String(app.grossAmount) : "");
  const [advanceRecovery, setAdvanceRecovery] = useState(app.advanceRecoveryAmount != null ? String(app.advanceRecoveryAmount) : "");
  const [retention, setRetention] = useState(app.retentionAmount != null ? String(app.retentionAmount) : "");
  const [deductions, setDeductions] = useState(app.deductionsTotal != null ? String(app.deductionsTotal) : "");
  const [net, setNet] = useState(app.netAmount != null ? String(app.netAmount) : "");
  const [vat, setVat] = useState(app.vatAmount != null ? String(app.vatAmount) : "");
  const [payable, setPayable] = useState(app.payableAmount != null ? String(app.payableAmount) : "");
  const [differences, setDifferences] = useState<DifferenceRow[]>([]);
  const [rowSeq, setRowSeq] = useState(0);
  const [localError, setLocalError] = useState<string | null>(null);

  const money = (value: number | null | undefined) =>
    value != null ? formatCurrency(value, app.currency, { locale, numerals }) : "—";

  const updateDifference = (key: string, patch: Partial<DifferenceRow>) => {
    setDifferences((rows) => rows.map((row) => (row.key === key ? { ...row, ...patch } : row)));
  };

  const addDifference = () => {
    setRowSeq((n) => n + 1);
    setDifferences((rows) => [
      ...rows,
      {
        key: `new-${rowSeq}`,
        scope: "line",
        applicationLineId: "",
        submittedAmount: "",
        certifiedAmount: "",
        reasonCode: "quantity_not_accepted",
        explanation: "",
        disputeStatus: "disputed",
      },
    ]);
  };

  const submit = () => {
    setLocalError(null);
    const numericFields = [
      workTotal,
      variationTotal,
      gross,
      advanceRecovery,
      retention,
      deductions,
      net,
      vat,
      payable,
    ];
    if (
      !certifiedDate ||
      !receivedDate ||
      numericFields.some((value) => value.trim() === "" || !Number.isFinite(Number(value)))
    ) {
      setLocalError(t("requiredCertificationFields"));
      return;
    }
    for (const row of differences) {
      if (
        row.submittedAmount.trim() === "" ||
        row.certifiedAmount.trim() === "" ||
        !Number.isFinite(Number(row.submittedAmount)) ||
        !Number.isFinite(Number(row.certifiedAmount))
      ) {
        setLocalError(t("invalidDifferenceRow"));
        return;
      }
    }
    recordMutation.mutate({
      id: app.id,
      body: {
        certifiedDate,
        receivedDate,
        certifiedWorkTotal: Number(workTotal),
        certifiedVariationTotal: Number(variationTotal),
        certifiedGross: Number(gross),
        certifiedAdvanceRecovery: Number(advanceRecovery),
        certifiedRetention: Number(retention),
        certifiedDeductions: Number(deductions),
        certifiedNet: Number(net),
        certifiedVat: Number(vat),
        certifiedPayable: Number(payable),
        externalRef: externalRef.trim() || null,
        certifiedPdfFileId: null,
        differences:
          differences.length > 0
            ? differences.map((row) => ({
                scope: row.scope,
                applicationLineId: row.applicationLineId || null,
                submittedAmount: Number(row.submittedAmount),
                certifiedAmount: Number(row.certifiedAmount),
                reasonCode: row.reasonCode,
                explanation: row.explanation.trim() || null,
                disputeStatus: row.disputeStatus,
              }))
            : null,
      },
    });
  };

  return (
    <Card className="space-y-4 p-4">
      <div>
        <div className="text-ui font-medium">{t("recordCertification")}</div>
        <div className="text-caption text-muted-foreground">{t("certificationEntryNote")}</div>
      </div>

      <div>
        <div className="mb-2 text-caption text-muted-foreground">{t("submittedReference")}</div>
        <div className="grid gap-2 text-ui md:grid-cols-4">
          <div><span className="text-muted-foreground">{t("grossAmount")}: </span>{money(app.grossAmount)}</div>
          <div><span className="text-muted-foreground">{t("retention")}: </span>{money(app.retentionAmount)}</div>
          <div><span className="text-muted-foreground">{t("netAmount")}: </span>{money(app.netAmount)}</div>
          <div><span className="text-muted-foreground">{t("payableAmount")}: </span>{money(app.payableAmount)}</div>
        </div>
      </div>

      <div className="grid gap-3 border-t border-border pt-4 md:grid-cols-3">
        <div className="flex flex-col gap-1">
          <label className="text-caption text-muted-foreground" htmlFor="cert-date">{t("certifiedDate")}</label>
          <input id="cert-date" type="date" className="h-9 rounded border px-2" value={certifiedDate} onChange={(e) => setCertifiedDate(e.target.value)} />
        </div>
        <div className="flex flex-col gap-1">
          <label className="text-caption text-muted-foreground" htmlFor="cert-received-date">{t("certifiedReceivedDate")}</label>
          <input id="cert-received-date" type="date" className="h-9 rounded border px-2" value={receivedDate} onChange={(e) => setReceivedDate(e.target.value)} />
        </div>
        <div className="flex flex-col gap-1">
          <label className="text-caption text-muted-foreground" htmlFor="cert-external-ref">{t("externalRef")}</label>
          <input id="cert-external-ref" className="h-9 rounded border px-2" value={externalRef} onChange={(e) => setExternalRef(e.target.value)} />
        </div>
      </div>

      <div className="grid gap-3 md:grid-cols-3">
        {[
          { id: "cert-work-total", label: t("periodWorkTotal"), value: workTotal, set: setWorkTotal },
          { id: "cert-variation-total", label: t("certifiedVariationTotal"), value: variationTotal, set: setVariationTotal },
          { id: "cert-gross", label: t("certifiedGross"), value: gross, set: setGross },
          { id: "cert-advance", label: t("certifiedAdvanceRecovery"), value: advanceRecovery, set: setAdvanceRecovery },
          { id: "cert-retention", label: t("certifiedRetention"), value: retention, set: setRetention },
          { id: "cert-deductions", label: t("certifiedDeductions"), value: deductions, set: setDeductions },
          { id: "cert-net", label: t("certifiedNet"), value: net, set: setNet },
          { id: "cert-vat", label: t("certifiedVat"), value: vat, set: setVat },
          { id: "cert-payable", label: t("certifiedPayable"), value: payable, set: setPayable },
        ].map((field) => (
          <div key={field.id} className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor={field.id}>{field.label}</label>
            <input
              id={field.id}
              type="number"
              step="any"
              className="h-9 rounded border px-2"
              value={field.value}
              onChange={(e) => field.set(e.target.value)}
            />
          </div>
        ))}
      </div>

      <div className="space-y-2 border-t border-border pt-4">
        <div className="text-caption text-muted-foreground">{t("certificationDifferenceNote")}</div>
        {differences.map((row) => (
          <div key={row.key} className="grid gap-2 rounded border border-border p-2 md:grid-cols-4">
            <select
              aria-label={t("differenceScope")}
              className="h-9 rounded border px-2"
              value={row.scope}
              onChange={(e) =>
                updateDifference(row.key, {
                  scope: e.target.value,
                  applicationLineId: e.target.value === "line" ? row.applicationLineId : "",
                })
              }
            >
              {DIFFERENCE_SCOPES.map((scope) => (
                <option key={scope} value={scope}>{t(`differenceScopes.${scope}`)}</option>
              ))}
            </select>
            <select
              aria-label={t("applicationLine")}
              className="h-9 rounded border px-2"
              value={row.applicationLineId}
              onChange={(e) => updateDifference(row.key, { applicationLineId: e.target.value })}
              disabled={row.scope !== "line"}
            >
              <option value="">—</option>
              {lineOptions.map((line) => (
                <option key={line.id} value={line.id}>{line.label}</option>
              ))}
            </select>
            <select
              aria-label={t("differenceReason")}
              className="h-9 rounded border px-2"
              value={row.reasonCode}
              onChange={(e) => updateDifference(row.key, { reasonCode: e.target.value })}
            >
              {DIFFERENCE_REASONS.map((reason) => (
                <option key={reason} value={reason}>{t(`differenceReasons.${reason}`)}</option>
              ))}
            </select>
            <select
              aria-label={t("disputeStatus")}
              className="h-9 rounded border px-2"
              value={row.disputeStatus}
              onChange={(e) => updateDifference(row.key, { disputeStatus: e.target.value })}
            >
              {DISPUTE_STATUSES.map((status) => (
                <option key={status} value={status}>{t(`disputeStatuses.${status}`)}</option>
              ))}
            </select>
            <label className="flex flex-col gap-1 text-caption text-muted-foreground">
              {t("submittedAmount")}
              <input
                type="number"
                step="any"
                className="h-9 rounded border px-2"
                value={row.submittedAmount}
                onChange={(e) => updateDifference(row.key, { submittedAmount: e.target.value })}
              />
            </label>
            <label className="flex flex-col gap-1 text-caption text-muted-foreground">
              {t("certifiedAmount")}
              <input
                type="number"
                step="any"
                className="h-9 rounded border px-2"
                value={row.certifiedAmount}
                onChange={(e) => updateDifference(row.key, { certifiedAmount: e.target.value })}
              />
            </label>
            <label className="flex flex-col gap-1 text-caption text-muted-foreground md:col-span-2">
              {t("explanation")}
              <input
                className="h-9 rounded border px-2"
                value={row.explanation}
                onChange={(e) => updateDifference(row.key, { explanation: e.target.value })}
              />
            </label>
            <div className="md:col-span-1">
              <Button
                size="sm"
                variant="outline"
                onClick={() => setDifferences((rows) => rows.filter((item) => item.key !== row.key))}
              >
                {t("remove")}
              </Button>
            </div>
          </div>
        ))}
        <Button size="sm" variant="outline" onClick={addDifference}>
          {t("addDifference")}
        </Button>
      </div>

      <ErrorLine error={recordMutation.error} />
      {localError ? (
        <div role="alert" className="text-ui text-danger-900">{localError}</div>
      ) : null}
      <div>
        <Button size="sm" onClick={submit} disabled={recordMutation.isPending}>
          {t("recordCertification")}
        </Button>
      </div>
    </Card>
  );
}

function LifecycleActions({
  app,
  userId,
  canReview,
  canSubmit,
  canCreate,
  canUpdate,
}: {
  app: PaymentApplicationDetailDto;
  userId: string | undefined;
  canReview: boolean;
  canSubmit: boolean;
  canCreate: boolean;
  canUpdate: boolean;
}) {
  const t = useTranslations("contracts");
  const router = useRouter();
  const actionMutation = usePaymentApplicationAction();
  const [reviewComment, setReviewComment] = useState("");
  const [returnReason, setReturnReason] = useState("");
  const [submitChannel, setSubmitChannel] = useState(app.submissionChannel ?? "portal");
  const [submitDate, setSubmitDate] = useState(app.expectedCertificationDate ?? "");
  const [reviseReason, setReviseReason] = useState("");
  const [cancelReason, setCancelReason] = useState("");
  const [localError, setLocalError] = useState<string | null>(null);

  const canReviewNow = app.status === "pending_review" && canReview;
  const canSubmitNow = app.status === "reviewed" && canSubmit;
  const canReturnNow = app.status === "submitted" && canSubmit;
  const canReviseNow = app.status === "returned" && canCreate;
  const canCancelNow = (app.status === "pending_review" || app.status === "reviewed") && canUpdate;

  if (!canReviewNow && !canSubmitNow && !canReturnNow && !canReviseNow && !canCancelNow) {
    return null;
  }

  const isPreparer = Boolean(userId && userId === app.preparedBy);

  const submitToClient = () => {
    setLocalError(null);
    actionMutation.mutate({
      id: app.id,
      action: "submit",
      submissionChannel: submitChannel,
      expectedCertificationDate: submitDate || null,
    });
  };

  const recordReturn = () => {
    setLocalError(null);
    if (!returnReason.trim()) {
      setLocalError(t("returnReasonRequired"));
      return;
    }
    actionMutation.mutate({ id: app.id, action: "return", reason: returnReason.trim() });
  };

  const createRevision = () => {
    setLocalError(null);
    actionMutation.mutate(
      { id: app.id, action: "revise", reason: reviseReason.trim() || null },
      { onSuccess: (created) => router.push(`/contracts/payment-applications/${created.id}`) },
    );
  };

  return (
    <Card className="space-y-4 p-4">
      <div className="text-ui font-medium">{t("reviewDecision")}</div>

      {canReviewNow ? (
        <div className="space-y-2">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="payment-app-decision-comment">
              {t("reviewComment")}
            </label>
            <input
              id="payment-app-decision-comment"
              className="h-9 rounded border px-2"
              value={reviewComment}
              onChange={(e) => setReviewComment(e.target.value)}
            />
          </div>
          {isPreparer ? <div className="text-caption text-muted-foreground">{t("selfApprovalNote")}</div> : null}
          <div className="flex flex-wrap gap-2">
            <Button
              size="sm"
              onClick={() => actionMutation.mutate({ id: app.id, action: "approveReview", comment: reviewComment || null })}
              disabled={actionMutation.isPending || isPreparer}
            >
              {t("approveReview")}
            </Button>
            <Button
              size="sm"
              variant="outline"
              onClick={() => actionMutation.mutate({ id: app.id, action: "rejectReview", comment: reviewComment || null })}
              disabled={actionMutation.isPending}
            >
              {t("rejectReview")}
            </Button>
          </div>
        </div>
      ) : null}

      {canSubmitNow ? (
        <div className="space-y-2">
          <div className="grid gap-3 md:grid-cols-2">
            <div className="flex flex-col gap-1">
              <label className="text-caption text-muted-foreground" htmlFor="payment-app-submit-channel">
                {t("submissionChannel")}
              </label>
              <select
                id="payment-app-submit-channel"
                className="h-9 rounded border px-2"
                value={submitChannel}
                onChange={(e) => setSubmitChannel(e.target.value)}
              >
                {SUBMISSION_CHANNELS.map((channel) => (
                  <option key={channel} value={channel}>
                    {t(`submissionChannels.${channel}`)}
                  </option>
                ))}
              </select>
            </div>
            <div className="flex flex-col gap-1">
              <label className="text-caption text-muted-foreground" htmlFor="payment-app-submit-date">
                {t("expectedCertificationDate")}
              </label>
              <input
                id="payment-app-submit-date"
                type="date"
                className="h-9 rounded border px-2"
                value={submitDate}
                onChange={(e) => setSubmitDate(e.target.value)}
              />
            </div>
          </div>
          <Button size="sm" onClick={submitToClient} disabled={actionMutation.isPending}>
            {t("submitToClient")}
          </Button>
        </div>
      ) : null}

      {canReturnNow ? (
        <div className="space-y-2">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="payment-app-return-reason">
              {t("returnReason")}
            </label>
            <input
              id="payment-app-return-reason"
              className="h-9 rounded border px-2"
              value={returnReason}
              onChange={(e) => setReturnReason(e.target.value)}
            />
          </div>
          <Button size="sm" variant="outline" onClick={recordReturn} disabled={actionMutation.isPending}>
            {t("recordClientReturn")}
          </Button>
        </div>
      ) : null}

      {canReviseNow ? (
        <div className="space-y-2">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="payment-app-revise-reason">
              {t("reviseNote")}
            </label>
            <input
              id="payment-app-revise-reason"
              className="h-9 rounded border px-2"
              value={reviseReason}
              onChange={(e) => setReviseReason(e.target.value)}
            />
          </div>
          <Button size="sm" onClick={createRevision} disabled={actionMutation.isPending}>
            {t("createRevision")}
          </Button>
        </div>
      ) : null}

      {canCancelNow ? (
        <div className="grid gap-2 border-t border-border pt-4 md:grid-cols-[1fr_auto] md:items-end">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="payment-app-lifecycle-cancel-reason">
              {t("cancelReason")}
            </label>
            <input
              id="payment-app-lifecycle-cancel-reason"
              className="h-9 rounded border px-2"
              value={cancelReason}
              onChange={(e) => setCancelReason(e.target.value)}
            />
          </div>
          <Button
            size="sm"
            variant="outline"
            onClick={() => actionMutation.mutate({ id: app.id, action: "cancel", reason: cancelReason.trim() || null })}
            disabled={actionMutation.isPending}
          >
            {t("cancelApplication")}
          </Button>
        </div>
      ) : null}

      <ErrorLine error={actionMutation.error} />
      {localError ? (
        <div role="alert" className="text-ui text-danger-900">
          {localError}
        </div>
      ) : null}
    </Card>
  );
}

export function PaymentApplicationDetail({ id }: { id: string }) {
  const t = useTranslations("contracts");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user, can } = useAuth();
  const numerals = user?.numerals ?? null;
  const router = useRouter();
  const query = usePaymentApplication(id);
  const historyQuery = usePaymentApplicationHistory(id);
  const contractQuery = useContract(query.data?.contractId);
  const boqQuery = useBoqItems(query.data?.contractId);

  if (query.isLoading) {
    return <Card className="h-40 animate-pulse" />;
  }
  if (query.isError || !query.data) {
    return (
      <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
        <div className="flex items-center gap-2 text-ui text-danger-900">
          <AlertTriangle className="h-4 w-4" />
          <span role="alert">{tErrors(resolveErrorKey(query.error))}</span>
        </div>
      </Card>
    );
  }

  const app = query.data;
  const contract = contractQuery.data;
  const version = contract?.currentVersion ?? null;
  const boqById = new Map((boqQuery.data ?? []).map((item) => [item.id, item] as const));
  const lines = app.lines ?? [];
  const deductions = app.deductions ?? [];
  const certificate = app.certificate ?? null;
  const differences = certificate?.differences ?? [];
  const history = historyQuery.data ?? [];
  const isCertified =
    Boolean(certificate) ||
    ["certified", "invoiced", "partially_collected", "collected"].includes(app.status);
  const effectiveCollectionState = app.collectionState ?? app.status;
  const paidKey: "statePaid" | "statePartiallyPaid" | "stateNotPaid" =
    effectiveCollectionState === "collected"
      ? "statePaid"
      : effectiveCollectionState === "partially_collected"
        ? "statePartiallyPaid"
        : "stateNotPaid";
  const isFrozen = FROZEN_STATUSES.has(app.status);
  const canUpdate = can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_UPDATE);
  const canReview = can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_REVIEW);
  const canSubmit = can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_SUBMIT);
  const canCreate = can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_CREATE);
  const canRecordCertification = can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_RECORD_CERTIFICATION);

  const money = (value: number | null | undefined) =>
    value != null ? formatCurrency(value, app.currency, { locale, numerals }) : "—";
  const date = (value: string | null | undefined) =>
    value ? formatDateValue(value, { locale, numerals, dateStyle: "short" }) : "—";
  const descriptionFor = (item: { descriptionAr: string | null; descriptionEn: string | null }) =>
    locale === "ar"
      ? (item.descriptionAr ?? item.descriptionEn ?? "—")
      : (item.descriptionEn ?? item.descriptionAr ?? "—");
  const lineOptions = lines.map((line) => {
    const boq = boqById.get(line.boqItemId);
    const label = boq ? `${boq.itemNo} — ${descriptionFor(boq)}` : line.boqItemId;
    return { id: line.id, label };
  });

  const overBoqCount = lines.filter((line) => line.overBoq).length;
  const unverifiedCount = lines.filter((line) => !line.progressVerified).length;
  const payableValue = app.certifiedPayable ?? app.payableAmount ?? app.netAmount ?? app.grossAmount;
  const stageOrder = ["draft", "pending_review", "submitted", "certified", "collected"];
  const currentStageIndex = (() => {
    if (app.status === "collected") return 4;
    if (app.status === "certified" || app.status === "invoiced" || app.status === "partially_collected") return 3;
    if (app.status === "submitted") return 2;
    if (app.status === "pending_review" || app.status === "returned") return 1;
    return 0;
  })();
  const lifecycleSteps: WorkflowStep[] = [
    { id: "draft", label: t("stepDraft") },
    { id: "review", label: t("stepReview") },
    { id: "client", label: t("stepClient") },
    { id: "certified", label: t("stepCertified") },
    { id: "paid", label: t("stepPaid") },
  ].map((step, idx) => ({
    id: stageOrder[idx] ?? step.id,
    label: step.label,
    state:
      idx < currentStageIndex
        ? "completed"
        : idx === currentStageIndex
          ? app.status === "returned"
            ? "blocked"
            : "current"
          : "upcoming",
  }));

  return (
    <>
      <PageHeader
        title={app.applicationNumber}
        subtitle={`${date(app.periodStart)} - ${date(app.periodEnd)}`}
        status={<RecordStatus domain="paymentApplication" value={app.status} />}
        actions={
          <Button size="sm" variant="outline" onClick={() => router.push("/contracts/payment-applications")}>
            {t("backToPaymentApplications")}
          </Button>
        }
      />

      <div className="space-y-4">
        <KpiRow>
          <StatTile label={t("periodWorkTotal")} value={money(app.periodWorkTotal)} />
          <StatTile label={t("retentionAmount")} value={money(app.retentionAmount)} />
          <StatTile label={t("vatAmount")} value={money(app.vatAmount)} />
          <StatTile label={t("payableAmount")} value={money(payableValue)} tone="ok" />
        </KpiRow>

        {overBoqCount > 0 || unverifiedCount > 0 ? (
          <InfoBanner tone="warn">
            {t("attentionLinesBanner", { overBoq: overBoqCount, unverified: unverifiedCount })}
          </InfoBanner>
        ) : null}

        <Card className="space-y-3 p-4">
          <Overline>{t("lifecycleTitle")}</Overline>
          <WorkflowStepper steps={lifecycleSteps} orientation="vertical" />
        </Card>

        {isFrozen ? (
          <Card className="space-y-2 p-4">
            <div className="text-ui font-medium">{t("applicationSnapshot")}</div>
            <div className="text-ui text-muted-foreground">{t("applicationFrozenNote")}</div>
            <div className="grid gap-2 text-caption md:grid-cols-3">
              <div>
                <div className="text-muted-foreground">{t("submittedAt")}</div>
                <div className="text-foreground">{date(app.submittedAt)}</div>
              </div>
              <div>
                <div className="text-muted-foreground">{t("submittedBy")}</div>
                <div className="text-foreground">{app.submittedBy ?? "—"}</div>
              </div>
              <div>
                <div className="text-muted-foreground">{t("submissionChannel")}</div>
                <div className="text-foreground">{app.submissionChannel ?? "—"}</div>
              </div>
            </div>
          </Card>
        ) : null}

        {app.status === "draft" ? <DraftPanel app={app} canUpdate={canUpdate} /> : null}

        {app.status !== "draft" ? (
          <LifecycleActions
            app={app}
            userId={user?.id}
            canReview={canReview}
            canSubmit={canSubmit}
            canCreate={canCreate}
            canUpdate={canUpdate}
          />
        ) : null}

        {app.status === "submitted" && canRecordCertification ? (
          <CertificationPanel app={app} lineOptions={lineOptions} />
        ) : null}

        <Card className="grid gap-3 p-4 md:grid-cols-2">
          <div>
            <div className="text-caption text-muted-foreground">{t("contract")}</div>
            <button
              type="button"
              className="text-start text-ui text-primary underline-offset-2 hover:underline"
              onClick={() => router.push(`/contracts/${app.contractId}`)}
            >
              {contract?.contractNumber ?? app.contractId}
            </button>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("project")}</div>
            <div className="text-ui">{app.projectId}</div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("status")}</div>
            <div className="text-ui">{app.status}</div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("currency")}</div>
            <div className="text-ui">{app.currency}</div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("revision")}</div>
            <div className="text-ui">{app.revisionNo}</div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("measurementSheetTitle")}</div>
            <Button
              size="sm"
              variant="outline"
              onClick={() => router.push(`/contracts/${app.contractId}/measurements/${app.measurementSheetId}`)}
            >
              {t("openMeasurementSheet")}
            </Button>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("expectedCertification")}</div>
            <div className="text-ui">{date(app.expectedCertificationDate)}</div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("submittedAt")}</div>
            <div className="text-ui">{date(app.submittedAt)}</div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("preparedBy")}</div>
            <div className="text-ui">{app.preparedBy}</div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("reviewedBy")}</div>
            <div className="text-ui">{app.reviewedBy ?? "—"}</div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("reviewedAt")}</div>
            <div className="text-ui">{date(app.reviewedAt)}</div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("calcFormulaVersion")}</div>
            <div className="text-ui">{app.calcFormulaVersion}</div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("calcAt")}</div>
            <div className="text-ui">{date(app.calcAt)}</div>
          </div>
          {app.supersedesId ? (
            <div>
              <div className="text-caption text-muted-foreground">{t("supersedes")}</div>
              <Button
                size="sm"
                variant="outline"
                onClick={() => router.push(`/contracts/payment-applications/${app.supersedesId}`)}
              >
                {t("openPreviousRevision")}
              </Button>
            </div>
          ) : null}
          {app.returnedReason ? (
            <div className="md:col-span-2">
              <div className="text-caption text-muted-foreground">{t("returnedReason")}</div>
              <div className="text-ui">{app.returnedReason}</div>
            </div>
          ) : null}
        </Card>

        <Card className="space-y-3 p-4">
          <div>
            <div className="text-ui font-medium">{t("backendAmountsTitle")}</div>
            <div className="text-caption text-muted-foreground">{t("backendAmountsNote")}</div>
          </div>
          <div className="grid gap-3 md:grid-cols-3">
            <div>
              <div className="text-caption text-muted-foreground">{t("periodWorkTotal")}</div>
              <div className="text-ui">{money(app.periodWorkTotal)}</div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">{t("variationTotal")}</div>
              <div className="text-ui">{money(app.variationTotal)}</div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">{t("grossAmount")}</div>
              <div className="text-ui">{money(app.grossAmount)}</div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">
                {t("advanceRecovery")}
                {version?.advanceRecoveryPct != null
                  ? ` (${formatNumber(version.advanceRecoveryPct, { locale, numerals, maximumFractionDigits: 2 })}%)`
                  : ""}
              </div>
              <div className="text-ui">{money(app.advanceRecoveryAmount)}</div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">
                {t("retention")}
                {version?.retentionPct != null
                  ? ` (${formatNumber(version.retentionPct, { locale, numerals, maximumFractionDigits: 2 })}%)`
                  : ""}
              </div>
              <div className="text-ui">{money(app.retentionAmount)}</div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">{t("deductionsTotal")}</div>
              <div className="text-ui">{money(app.deductionsTotal)}</div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">{t("netAmount")}</div>
              <div className="text-ui">{money(app.netAmount)}</div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">{t("vatRate")}</div>
              <div className="text-ui">
                {app.vatRatePct != null
                  ? `${formatNumber(app.vatRatePct, { locale, numerals, maximumFractionDigits: 2 })}%`
                  : "—"}
              </div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">{t("vat")}</div>
              <div className="text-ui">{money(app.vatAmount)}</div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">{t("payableAmount")}</div>
              <div className="text-ui">{money(app.payableAmount)}</div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">{t("cumulativeWorkToDate")}</div>
              <div className="text-ui">{money(app.cumulativeWorkToDate)}</div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">{t("previousCertifiedGross")}</div>
              <div className="text-ui">{money(app.previousCertifiedGross)}</div>
            </div>
          </div>
        </Card>

        <Card className="p-4">
          <div className="mb-3 text-ui font-medium">{t("paymentStatesTitle")}</div>
          <div className="grid gap-3 md:grid-cols-3">
            <div>
              <div className="text-caption text-muted-foreground">{t("submittedState")}</div>
              <div className="text-ui">{app.submittedAt ? date(app.submittedAt) : t("stateNotSubmitted")}</div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">{t("certifiedState")}</div>
              <div className="text-ui">
                {certificate
                  ? `${certificate.certificateNumber} · ${date(certificate.certifiedDate)}`
                  : isCertified
                    ? t("stateCertified")
                    : t("stateNotCertified")}
              </div>
            </div>
            <div>
              <div className="text-caption text-muted-foreground">{t("paidState")}</div>
              <div className="text-ui">{t(paidKey)}</div>
            </div>
          </div>
          {app.receivableId ? (
            <div className="mt-3 space-y-2 border-t border-border pt-3">
              <div className="grid gap-3 md:grid-cols-3">
                <div>
                  <div className="text-caption text-muted-foreground">{t("collectionState")}</div>
                  <div className="text-ui">
                    {app.collectionState
                      ? t(COLLECTION_STATE_KEYS[app.collectionState as keyof typeof COLLECTION_STATE_KEYS] ?? COLLECTION_STATE_KEYS.outstanding)
                      : "—"}
                  </div>
                </div>
                <div>
                  <div className="text-caption text-muted-foreground">{t("collectedAmount")}</div>
                  <div className="text-ui">{money(app.receivedAmountBase)}</div>
                </div>
                <div>
                  <div className="text-caption text-muted-foreground">{t("certifiedReceivedDate")}</div>
                  <div className="text-ui">{date(app.receivedDate)}</div>
                </div>
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <span className="text-caption text-muted-foreground">{t("receivableLink")}:</span>
                <span className="break-all font-mono text-caption text-foreground">{app.receivableId}</span>
                <Button size="sm" variant="outline" onClick={() => router.push("/cash/receivables")}>
                  {t("openReceivables")}
                </Button>
              </div>
            </div>
          ) : (
            <p className="mt-3 text-caption text-muted-foreground">{t("receivableNotLinked")}</p>
          )}
        </Card>

        <div className="flex flex-wrap justify-end gap-2">
          <RecordHistoryLink entityType="contracts.payment_application" entityId={app.id} />
        </div>

        <RevenueJourney
          contractId={app.contractId}
          measurementSheetId={app.measurementSheetId}
          applicationId={app.id}
        />

        {certificate ? (
          <Card className="overflow-hidden">
            <div className="border-b border-border px-4 py-3 text-ui font-medium">{t("submittedVsCertifiedTitle")}</div>
            <div className="overflow-x-auto">
              <table className="w-full min-w-[900px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("amount")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("submittedState")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("certifiedState")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("varianceColumn")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("collectedAmount")}</th>
                  </tr>
                </thead>
                <tbody>
                  <tr className="border-b border-border">
                    <td className="px-4 py-3 font-medium text-foreground">{t("grossAmount")}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(app.grossAmount)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(certificate.certifiedGross)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(certificate.differenceGross)}</td>
                    <td className="px-4 py-3 text-muted-foreground">—</td>
                  </tr>
                  <tr className="border-b border-border">
                    <td className="px-4 py-3 font-medium text-foreground">{t("advanceRecovery")}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(app.advanceRecoveryAmount)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(certificate.certifiedAdvanceRecovery)}</td>
                    <td className="px-4 py-3 text-muted-foreground">—</td>
                    <td className="px-4 py-3 text-muted-foreground">—</td>
                  </tr>
                  <tr className="border-b border-border">
                    <td className="px-4 py-3 font-medium text-foreground">{t("retention")}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(app.retentionAmount)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(certificate.certifiedRetention)}</td>
                    <td className="px-4 py-3 text-muted-foreground">—</td>
                    <td className="px-4 py-3 text-muted-foreground">—</td>
                  </tr>
                  <tr className="border-b border-border">
                    <td className="px-4 py-3 font-medium text-foreground">{t("deductionsTotal")}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(app.deductionsTotal)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(certificate.certifiedDeductions)}</td>
                    <td className="px-4 py-3 text-muted-foreground">—</td>
                    <td className="px-4 py-3 text-muted-foreground">—</td>
                  </tr>
                  <tr className="border-b border-border">
                    <td className="px-4 py-3 font-medium text-foreground">{t("netAmount")}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(app.netAmount)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(certificate.certifiedNet)}</td>
                    <td className="px-4 py-3 text-muted-foreground">—</td>
                    <td className="px-4 py-3 text-muted-foreground">—</td>
                  </tr>
                  <tr className="border-b border-border">
                    <td className="px-4 py-3 font-medium text-foreground">{t("vat")}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(app.vatAmount)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(certificate.certifiedVat)}</td>
                    <td className="px-4 py-3 text-muted-foreground">—</td>
                    <td className="px-4 py-3 text-muted-foreground">—</td>
                  </tr>
                  <tr className="border-b border-border last:border-0">
                    <td className="px-4 py-3 font-medium text-foreground">{t("payableAmount")}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(app.payableAmount)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(certificate.certifiedPayable)}</td>
                    <td className="px-4 py-3 text-muted-foreground">{money(certificate.differencePayable)}</td>
                    <td className="px-4 py-3 text-muted-foreground">
                      {app.receivableId ? money(app.receivedAmountBase) : "—"}
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>
            <div className="border-t border-border px-4 py-2 text-caption text-muted-foreground">
              {app.receivableId ? t("receivableCollectionNote") : t("receivableNotLinked")}
            </div>
          </Card>
        ) : null}

        {certificate ? (
          <Card className="overflow-hidden">
            <div className="border-b border-border px-4 py-3 text-ui font-medium">
              {t("certification")} · {certificate.certificateNumber}
            </div>
            <div className="grid gap-3 p-4 md:grid-cols-3">
              <div>
                <div className="text-caption text-muted-foreground">{t("certificateNumber")}</div>
                <div className="text-ui">{certificate.certificateNumber}</div>
              </div>
              <div>
                <div className="text-caption text-muted-foreground">{t("externalRef")}</div>
                <div className="text-ui">{certificate.externalRef ?? "—"}</div>
              </div>
              <div>
                <div className="text-caption text-muted-foreground">{t("certifiedDate")}</div>
                <div className="text-ui">{date(certificate.certifiedDate)}</div>
              </div>
              <div>
                <div className="text-caption text-muted-foreground">{t("certifiedReceivedDate")}</div>
                <div className="text-ui">{date(certificate.receivedDate)}</div>
              </div>
              <div>
                <div className="text-caption text-muted-foreground">{t("certifiedDueDate")}</div>
                <div className="text-ui">{date(certificate.dueDate)}</div>
              </div>
              <div>
                <div className="text-caption text-muted-foreground">{t("certifiedGross")}</div>
                <div className="text-ui">{money(certificate.certifiedGross)}</div>
              </div>
              <div>
                <div className="text-caption text-muted-foreground">{t("certifiedDeductions")}</div>
                <div className="text-ui">{money(certificate.certifiedDeductions)}</div>
              </div>
              <div>
                <div className="text-caption text-muted-foreground">{t("certifiedNet")}</div>
                <div className="text-ui">{money(certificate.certifiedNet)}</div>
              </div>
              <div>
                <div className="text-caption text-muted-foreground">{t("certifiedPayable")}</div>
                <div className="text-ui">{money(certificate.certifiedPayable)}</div>
              </div>
              <div>
                <div className="text-caption text-muted-foreground">{t("differenceGross")}</div>
                <div className="text-ui">{money(certificate.differenceGross)}</div>
              </div>
              <div>
                <div className="text-caption text-muted-foreground">{t("differencePayable")}</div>
                <div className="text-ui">{money(certificate.differencePayable)}</div>
              </div>
              <div>
                <div className="text-caption text-muted-foreground">{t("recordedBy")}</div>
                <div className="text-ui">{certificate.recordedBy}</div>
              </div>
            </div>
            <div className="border-t border-border px-4 py-3 text-ui font-medium">{t("certificateDifferences")}</div>
            {differences.length === 0 ? (
              <EmptyState
                icon={<FileText className="h-6 w-6" />}
                title={t("noCertificateDifferences")}
                description={t("noCertificateDifferences")}
              />
            ) : (
              <div className="overflow-x-auto">
                <table className="w-full min-w-[1000px] border-collapse text-ui">
                  <thead>
                    <tr className="border-b border-border text-start text-caption text-muted-foreground">
                      <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("differenceScope")}</th>
                      <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("differenceReason")}</th>
                      <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("submittedAmount")}</th>
                      <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("certifiedAmount")}</th>
                      <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("differenceAmount")}</th>
                      <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("disputeStatus")}</th>
                      <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("explanation")}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {differences.map((difference) => (
                      <tr key={difference.id} className="border-b border-border last:border-0">
                        <td className="px-4 py-3 font-medium text-foreground">{difference.scope}</td>
                        <td className="px-4 py-3 text-muted-foreground">{difference.reasonCode}</td>
                        <td className="px-4 py-3 text-muted-foreground">{money(difference.submittedAmount)}</td>
                        <td className="px-4 py-3 text-muted-foreground">{money(difference.certifiedAmount)}</td>
                        <td className="px-4 py-3 text-muted-foreground">{money(difference.differenceAmount)}</td>
                        <td className="px-4 py-3 text-muted-foreground">{difference.disputeStatus}</td>
                        <td className="px-4 py-3 text-muted-foreground">{difference.explanation ?? "—"}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
            <div className="border-t border-border px-4 py-2 text-caption text-muted-foreground">{t("differenceSignNote")}</div>
          </Card>
        ) : null}

        <Card className="overflow-hidden">
          <div className="border-b border-border px-4 py-3 text-ui font-medium">{t("lines")}</div>
          {lines.length === 0 ? (
            <EmptyState icon={<FileText className="h-6 w-6" />} title={t("noLines")} description={t("noLines")} />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full min-w-[1600px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("boqItem")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("unit")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("previousQty")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("currentQty")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("cumulativeQty")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("rate")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("previousAmount")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("currentAmount")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("cumulativeAmount")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("boqQty")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("overBoq")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("verified")}</th>
                  </tr>
                </thead>
                <tbody>
                  {lines.map((line) => {
                    const boq = boqById.get(line.boqItemId);
                    return (
                      <tr key={line.id} className="border-b border-border last:border-0">
                        <td className="px-4 py-3">
                          <div className="font-medium text-foreground">{boq?.itemNo ?? line.boqItemId}</div>
                          {boq ? (
                            <div className="text-caption text-muted-foreground">{descriptionFor(boq)}</div>
                          ) : null}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">{line.unitCode}</td>
                        <td className="px-4 py-3 text-muted-foreground">{formatNumber(line.previousQty, { locale, numerals, maximumFractionDigits: 6 })}</td>
                        <td className="px-4 py-3 text-muted-foreground">{formatNumber(line.currentQty, { locale, numerals, maximumFractionDigits: 6 })}</td>
                        <td className="px-4 py-3 text-muted-foreground">{formatNumber(line.cumulativeQty, { locale, numerals, maximumFractionDigits: 6 })}</td>
                        <td className="px-4 py-3 text-muted-foreground">{line.rate != null ? formatNumber(line.rate, { locale, numerals, maximumFractionDigits: 4 }) : "—"}</td>
                        <td className="px-4 py-3 text-muted-foreground">{money(line.previousAmount)}</td>
                        <td className="px-4 py-3 text-muted-foreground">{money(line.currentAmount)}</td>
                        <td className="px-4 py-3 text-muted-foreground">{money(line.cumulativeAmount)}</td>
                        <td className="px-4 py-3 text-muted-foreground">{formatNumber(line.boqQty, { locale, numerals, maximumFractionDigits: 6 })}</td>
                        <td className="px-4 py-3 text-muted-foreground">{line.overBoq ? t("yes") : t("no")}</td>
                        <td className="px-4 py-3 text-muted-foreground">{line.progressVerified ? t("yes") : t("no")}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </Card>

        <Card className="overflow-hidden">
          <div className="border-b border-border px-4 py-3 text-ui font-medium">{t("paymentHistoryTitle")}</div>
          {historyQuery.isLoading ? (
            <div className="p-4 text-caption text-muted-foreground">…</div>
          ) : historyQuery.isError ? (
            <div className="p-4 text-caption text-danger-900" role="alert">
              {tErrors(resolveErrorKey(historyQuery.error))}
            </div>
          ) : history.length === 0 ? (
            <EmptyState
              icon={<FileText className="h-6 w-6" />}
              title={t("paymentHistoryEmpty")}
              description={t("paymentHistoryEmpty")}
            />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full min-w-[900px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("paymentHistoryDate")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("paymentHistoryAction")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("paymentHistoryActor")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("paymentHistoryStatus")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("paymentHistoryDetails")}</th>
                  </tr>
                </thead>
                <tbody>
                  {history.map((entry) => (
                    <tr key={entry.id} className="border-b border-border last:border-0">
                      <td className="px-4 py-3 text-muted-foreground">{date(entry.occurredAt)}</td>
                      <td className="px-4 py-3 font-medium text-foreground">
                        {t(HISTORY_ACTION_KEYS[entry.action as keyof typeof HISTORY_ACTION_KEYS] ?? HISTORY_ACTION_KEYS.other)}
                      </td>
                      <td className="px-4 py-3 break-all font-mono text-caption text-muted-foreground">
                        {entry.actorId ?? "—"}
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">
                        {entry.previousStatus || entry.newStatus
                          ? `${entry.previousStatus ?? "—"} → ${entry.newStatus ?? "—"}`
                          : "—"}
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">{entry.details ?? "—"}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </Card>

        <Card className="overflow-hidden">
          <div className="border-b border-border px-4 py-3 text-ui font-medium">{t("deductions")}</div>
          {deductions.length === 0 ? (
            <EmptyState icon={<FileText className="h-6 w-6" />} title={t("noDeductions")} description={t("noDeductions")} />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full min-w-[700px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("deductionType")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("description")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("deductionAmount")}</th>
                  </tr>
                </thead>
                <tbody>
                  {deductions.map((deduction) => (
                    <tr key={deduction.id} className="border-b border-border last:border-0">
                      <td className="px-4 py-3 font-medium text-foreground">{deduction.deductionType}</td>
                      <td className="px-4 py-3 text-muted-foreground">{deduction.description}</td>
                      <td className="px-4 py-3 text-muted-foreground">{money(deduction.amount)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
          <div className="flex items-center justify-between border-t border-border px-4 py-3 text-ui">
            <span className="text-muted-foreground">{t("deductionsTotal")}</span>
            <span className="font-medium text-foreground">{money(app.deductionsTotal)}</span>
          </div>
        </Card>
      </div>
    </>
  );
}
