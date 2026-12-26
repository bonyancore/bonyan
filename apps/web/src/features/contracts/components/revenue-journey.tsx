"use client";

import type { ReactNode } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { Card } from "@/components/ui/card";
import { StatusChip } from "@/components/ui/status-chip";
import { WorkflowTimeline } from "@/components/ui/workflow-timeline";
import type { SemanticState } from "@/lib/status";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { formatCurrency, formatDateValue } from "@/lib/format";
import {
  useContract,
  useContractPaymentApplications,
  useContractRetention,
  useMeasurementSheets,
  usePaymentApplication,
} from "../queries";

type Tone = "neutral" | "primary" | "ok" | "warn" | "danger" | "info";

const CERTIFIED_APP_STATUSES = ["certified", "invoiced", "partially_collected", "collected"];
const COLLECTION_APP_STATUSES = ["invoiced", "partially_collected", "collected"];

const COLLECTION_STATE_KEYS = {
  outstanding: "collectionStates.outstanding",
  partially_collected: "collectionStates.partially_collected",
  collected: "collectionStates.collected",
} as const;

function sheetTone(status: string): Tone {
  switch (status) {
    case "verified":
      return "ok";
    case "locked":
      return "primary";
    case "draft":
      return "info";
    default:
      return "neutral";
  }
}

function appTone(status: string): Tone {
  switch (status) {
    case "certified":
    case "collected":
      return "ok";
    case "returned":
    case "cancelled":
      return "danger";
    case "pending_review":
    case "partially_collected":
      return "warn";
    case "draft":
      return "info";
    default:
      return "primary";
  }
}

function StageCard({
  number,
  title,
  state,
  tone = "neutral",
  children,
}: {
  number: number;
  title: string;
  state: string;
  tone?: Tone;
  children: ReactNode;
}) {
  return (
    <Card className="flex flex-col gap-2 p-4">
      <div className="flex items-start justify-between gap-2">
        <div className="text-ui font-medium">
          {number}. {title}
        </div>
        <StatusChip tone={tone}>{state}</StatusChip>
      </div>
      <div className="space-y-1.5 text-caption text-muted-foreground">{children}</div>
    </Card>
  );
}

function RecordId({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <span>{label}: </span>
      <span className="break-all font-mono text-caption text-foreground">{value}</span>
    </div>
  );
}

type JourneyEvent = {
  key: string;
  label: string;
  at?: string | null;
  detail?: string | null;
};

export function RevenueJourney({
  contractId,
  measurementSheetId,
  applicationId,
}: {
  contractId: string;
  measurementSheetId?: string;
  applicationId?: string;
}) {
  const t = useTranslations("contracts");
  const locale = useLocale();
  const { user, can } = useAuth();
  const numerals = user?.numerals ?? null;

  const canMeasure = can(PERMISSIONS.CONTRACTS_MEASUREMENT_VIEW);
  const canBoq = can(PERMISSIONS.CONTRACTS_BOQ_VIEW);
  const canPayment = can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_VIEW);
  const canRetention = can(PERMISSIONS.CONTRACTS_RETENTION_VIEW);
  const canCash = can(PERMISSIONS.CASH_RECEIVABLE_VIEW);

  const contractQuery = useContract(contractId);
  const sheetsQuery = useMeasurementSheets(canMeasure ? contractId : undefined);
  const appsQuery = useContractPaymentApplications(canPayment ? contractId : undefined);
  const retentionQuery = useContractRetention(contractId, canRetention);

  const sheets = sheetsQuery.data ?? [];
  const summaries = appsQuery.data ?? [];
  const summaryForApplication = applicationId
    ? summaries.find((item) => item.id === applicationId) ?? null
    : null;
  const summary = summaryForApplication ?? (applicationId || measurementSheetId ? null : summaries[0] ?? null);
  const detailId = applicationId ?? summary?.id;
  const appQuery = usePaymentApplication(detailId);
  const app = appQuery.data ?? null;

  const contract = contractQuery.data ?? null;
  const effectiveSheetId = measurementSheetId ?? app?.measurementSheetId;
  const focusedSheet = effectiveSheetId ? sheets.find((item) => item.id === effectiveSheetId) ?? null : null;
  const progressSheet = focusedSheet ?? (!measurementSheetId && !applicationId ? sheets[0] ?? null : null);
  const currency = app?.currency ?? contract?.currency ?? retentionQuery.data?.currency ?? "";
  const retention = retentionQuery.data ?? null;
  const certificate = app?.certificate ?? null;
  const appLedgerEntries = app && retention?.ledger
    ? retention.ledger.filter((entry) => entry.applicationId === app.id)
    : [];
  const appLedgerHeldTotal = appLedgerEntries
    .filter((entry) => entry.entryType === "held")
    .reduce((sum, entry) => sum + (entry.amount ?? 0), 0);

  const money = (value: number | null | undefined) =>
    value != null ? formatCurrency(value, currency, { locale, numerals }) : "—";
  const date = (value: string | null | undefined) =>
    value ? formatDateValue(value, { locale, numerals, dateStyle: "short" }) : "—";

  const sheetHref = (id: string) => `/contracts/${contractId}/measurements/${id}`;
  const appHref = (id: string) => `/contracts/payment-applications/${id}`;
  const boqHref = `/contracts/${contractId}/boq`;
  const retentionHref = `/contracts/${contractId}/retention`;
  const receivablesHref = "/cash/receivables";

  const boqIds = Array.from(new Set((app?.lines ?? []).map((line) => line.boqItemId)));
  const visibleBoqIds = boqIds.slice(0, 8);

  const effectiveStatus = app?.status ?? summary?.status ?? null;
  const isCertifiedState =
    Boolean(certificate) || (effectiveStatus !== null && CERTIFIED_APP_STATUSES.includes(effectiveStatus));
  const hasCertificationVariance =
    certificate != null &&
    ((certificate.differenceGross ?? 0) !== 0 ||
      (certificate.differencePayable ?? 0) !== 0 ||
      (certificate.differences?.length ?? 0) > 0);
  const isCollectionState = effectiveStatus !== null && COLLECTION_APP_STATUSES.includes(effectiveStatus);
  const receivableId = app?.receivableId ?? null;
  const collectionState = app?.collectionState ?? null;
  const receivableLinked = Boolean(receivableId);
  const currentApplicationNumber = summaryForApplication?.applicationNumber ?? app?.applicationNumber ?? null;
  const relatedSummaries = measurementSheetId
    ? currentApplicationNumber
      ? summaries.filter((item) => item.applicationNumber === currentApplicationNumber)
      : []
    : summaries;
  const currentSummaryId = app?.id ?? summary?.id;
  const otherSummaries = relatedSummaries.filter((item) => item.id !== currentSummaryId);

  const events: JourneyEvent[] = [];
  if (contract?.signedDate) {
    events.push({
      key: "contract-signed",
      label: t("journeyContractSigned"),
      at: contract.signedDate,
      detail: contract.contractNumber,
    });
  }
  if (app) {
    events.push({
      key: "calculated",
      label: t("journeyCalculated"),
      at: app.calcAt,
      detail: app.calcFormulaVersion,
    });
    if (app.reviewedAt || app.reviewedBy) {
      events.push({
        key: "reviewed",
        label: t("journeyReviewedEvent"),
        at: app.reviewedAt,
        detail: app.reviewedBy,
      });
    }
    if (app.submittedAt || app.submittedBy) {
      events.push({
        key: "submitted",
        label: t("journeySubmittedEvent"),
        at: app.submittedAt,
        detail: [app.submittedBy, app.submissionChannel].filter(Boolean).join(" · "),
      });
    }
    if (app.returnedReason) {
      events.push({
        key: "returned",
        label: t("journeyReturnedEvent"),
        detail: app.returnedReason,
      });
    }
    if (certificate) {
      events.push({
        key: "certified",
        label: t("journeyCertifiedEvent"),
        at: certificate.certifiedDate,
        detail: `${certificate.certificateNumber}${certificate.externalRef ? ` · ${certificate.externalRef}` : ""}`,
      });
      events.push({
        key: "certificate-received",
        label: t("journeyCertificateReceived"),
        at: certificate.receivedDate,
        detail: certificate.certificateNumber,
      });
    }
  }
  for (const release of (retention?.releases ?? []).slice(0, 5)) {
    events.push({
      key: `release-${release.id}`,
      label: `${t("journeyReleaseEvent")} · ${release.releaseNumber}`,
      at: release.decidedAt ?? release.requestedAt,
      detail: `${release.status}${release.decisionReason ? ` · ${release.decisionReason}` : ""}`,
    });
  }

  return (
    <Card className="space-y-4 p-4">
      <div>
        <div className="text-ui font-medium">{t("journeyTitle")}</div>
        <div className="text-caption text-muted-foreground">{t("journeySubtitle")}</div>
      </div>

      <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
        <StageCard
          number={1}
          title={t("journeyStageProgress")}
          state={progressSheet ? progressSheet.status : t("journeyNotApplicable")}
          tone={progressSheet ? sheetTone(progressSheet.status) : "neutral"}
        >
          {progressSheet ? (
            <>
              <div>
                {progressSheet.sheetNumber}
                {progressSheet.periodNo != null ? ` · ${t("period")}: ${progressSheet.periodNo}` : ""}
              </div>
              <RecordId label={t("journeySheetId")} value={progressSheet.id} />
              <div>
                {t("verified")}: {progressSheet.verifiedAt ? date(progressSheet.verifiedAt) : t("no")}
                {progressSheet.verifiedBy ? ` · ${progressSheet.verifiedBy}` : ""}
              </div>
              {canMeasure ? (
                <Link href={sheetHref(progressSheet.id)} className="text-primary hover:underline">
                  {t("openMeasurementSheet")}
                </Link>
              ) : null}
            </>
          ) : (
            <div>{t("journeyNoSheet")}</div>
          )}
        </StageCard>

        <StageCard
          number={2}
          title={t("journeyStageMeasurement")}
          state={
            measurementSheetId
              ? focusedSheet?.status ?? t("journeyNotApplicable")
              : sheets.length > 0
                ? t("journeySheetsCount", { count: sheets.length })
                : t("journeyNotApplicable")
          }
          tone={focusedSheet ? sheetTone(focusedSheet.status) : "neutral"}
        >
          {measurementSheetId ? (
            focusedSheet ? (
              <>
                <div>
                  {focusedSheet.sheetNumber} · {date(focusedSheet.periodStart)} - {date(focusedSheet.periodEnd)}
                </div>
                <RecordId label={t("journeySheetId")} value={focusedSheet.id} />
                {canMeasure ? (
                  <Link href={sheetHref(focusedSheet.id)} className="text-primary hover:underline">
                    {t("openMeasurementSheet")}
                  </Link>
                ) : null}
              </>
            ) : (
              <div>{t("journeyNoSheetLinked")}</div>
            )
          ) : sheets.length > 0 ? (
            <ul className="space-y-1.5">
              {sheets.map((sheet) => (
                <li key={sheet.id}>
                  {canMeasure ? (
                    <Link href={sheetHref(sheet.id)} className="text-primary hover:underline">
                      {sheet.sheetNumber} · {sheet.status}
                    </Link>
                  ) : (
                    <span>
                      {sheet.sheetNumber} · {sheet.status}
                    </span>
                  )}
                  <div className="break-all font-mono text-caption">{sheet.id}</div>
                </li>
              ))}
            </ul>
          ) : (
            <div>{t("journeyNoSheet")}</div>
          )}
        </StageCard>

        <StageCard
          number={3}
          title={t("journeyStageBoq")}
          state={
            boqIds.length > 0
              ? t("journeyBoqLinked")
              : contract?.currentVersionId
                ? t("journeyBoqContract")
                : t("journeyNotApplicable")
          }
          tone={boqIds.length > 0 || contract?.currentVersionId ? "ok" : "neutral"}
        >
          {contract?.currentVersionId ? (
            <RecordId label={t("currentVersion")} value={contract.currentVersionId} />
          ) : null}
          {boqIds.length > 0 ? (
            <>
              <div>
                {t("boq")}: {boqIds.length}
              </div>
              <div className="flex flex-wrap gap-1">
                {visibleBoqIds.map((id) => (
                  <span key={id} className="break-all rounded border border-border px-1.5 py-0.5 font-mono text-caption">
                    {id}
                  </span>
                ))}
                {boqIds.length > visibleBoqIds.length ? (
                  <span>+{boqIds.length - visibleBoqIds.length}</span>
                ) : null}
              </div>
            </>
          ) : (
            <div>{t("journeyNoBoqLines")}</div>
          )}
          {canBoq ? (
            <Link href={boqHref} className="text-primary hover:underline">
              {t("openBoq")}
            </Link>
          ) : null}
        </StageCard>

        <StageCard
          number={4}
          title={t("journeyStageApplication")}
          state={effectiveStatus ?? t("journeyNotApplicable")}
          tone={effectiveStatus ? appTone(effectiveStatus) : "neutral"}
        >
          {app ? (
            <>
              <div>
                {app.applicationNumber} · {t("revision")} {app.revisionNo}
                {app.periodNo != null ? ` · ${t("period")}: ${app.periodNo}` : ""}
              </div>
              <RecordId label={t("journeyApplicationId")} value={app.id} />
              <div>{t("payableAmount")}: {money(app.payableAmount)}</div>
              {app.supersedesId ? (
                <>
                  <RecordId label={t("supersedes")} value={app.supersedesId} />
                  {canPayment ? (
                    <Link href={appHref(app.supersedesId)} className="text-primary hover:underline">
                      {t("openPreviousRevision")}
                    </Link>
                  ) : null}
                </>
              ) : null}
              {canPayment ? (
                <Link href={appHref(app.id)} className="text-primary hover:underline">
                  {t("openApplication")}
                </Link>
              ) : null}
            </>
          ) : summary ? (
            <>
              <div>
                {summary.applicationNumber} · {t("revision")} {summary.revisionNo}
              </div>
              <RecordId label={t("journeyApplicationId")} value={summary.id} />
              {canPayment ? (
                <Link href={appHref(summary.id)} className="text-primary hover:underline">
                  {t("openApplication")}
                </Link>
              ) : null}
            </>
          ) : (
            <div>{measurementSheetId ? t("journeyNoApplicationForSheet") : t("journeyNoApplication")}</div>
          )}
          {otherSummaries.length > 0 ? (
            <div className="space-y-1 pt-1">
              <div>{t("journeyApplicationsAndRevisions")}</div>
              <ul className="space-y-1">
                {otherSummaries.map((item) => (
                  <li key={item.id}>
                    {canPayment ? (
                      <Link href={appHref(item.id)} className="text-primary hover:underline">
                        {item.applicationNumber} · {t("revision")} {item.revisionNo} · {item.status}
                      </Link>
                    ) : (
                      <span>
                        {item.applicationNumber} · {t("revision")} {item.revisionNo} · {item.status}
                      </span>
                    )}
                    <div className="break-all font-mono text-caption">{item.id}</div>
                  </li>
                ))}
              </ul>
            </div>
          ) : null}
        </StageCard>

        <StageCard
          number={5}
          title={t("journeyStageReview")}
          state={effectiveStatus ?? t("journeyNotApplicable")}
          tone={effectiveStatus ? appTone(effectiveStatus) : "neutral"}
        >
          {app ? (
            <>
              <div>
                {t("reviewedBy")}: {app.reviewedBy ?? "—"}
              </div>
              <div>
                {t("reviewedAt")}: {date(app.reviewedAt)}
              </div>
              <div>
                {t("submittedAt")}: {date(app.submittedAt)}
              </div>
              <div>
                {t("submittedBy")}: {app.submittedBy ?? "—"}
              </div>
              <div>
                {t("submissionChannel")}: {app.submissionChannel ?? "—"}
              </div>
              {app.returnedReason ? (
                <div className="rounded border border-danger-700/30 p-2 text-danger-900">
                  <div className="font-medium">{t("journeyReturned")}</div>
                  <div>{t("returnReason")}: {app.returnedReason}</div>
                </div>
              ) : null}
              {app.supersedesId ? (
                <div>
                  {t("journeyRevisedFrom")}:{" "}
                  {canPayment ? (
                    <Link href={appHref(app.supersedesId)} className="text-primary hover:underline">
                      {app.supersedesId}
                    </Link>
                  ) : (
                    <span className="break-all font-mono">{app.supersedesId}</span>
                  )}
                </div>
              ) : null}
            </>
          ) : summary ? (
            <>
              <div>{summary.status}</div>
              <div>
                {t("submittedAt")}: {date(summary.submittedAt)}
              </div>
            </>
          ) : (
            <div>{t("journeyNoApplication")}</div>
          )}
        </StageCard>

        <StageCard
          number={6}
          title={t("journeyStageCertification")}
          state={certificate ? app?.status ?? "certified" : effectiveStatus ?? t("journeyNotApplicable")}
          tone={
            certificate
              ? hasCertificationVariance
                ? "warn"
                : "ok"
              : effectiveStatus
                ? appTone(effectiveStatus)
                : "neutral"
          }
        >
          {certificate ? (
            <>
              <div>
                {certificate.certificateNumber}
                {certificate.externalRef ? ` · ${certificate.externalRef}` : ""}
              </div>
              <RecordId label={t("journeyCertificateId")} value={certificate.id} />
              <div>
                {t("certifiedDate")}: {date(certificate.certifiedDate)} · {t("certifiedReceivedDate")}:{" "}
                {date(certificate.receivedDate)}
              </div>
              <div>
                {t("certifiedPayable")}: {money(certificate.certifiedPayable)}
              </div>
              <div>
                {t("differenceGross")}: {money(certificate.differenceGross)} · {t("differencePayable")}:{" "}
                {money(certificate.differencePayable)}
              </div>
              {hasCertificationVariance ? (
                <div className="font-medium text-warn-900">{t("journeyPartialCertification")}</div>
              ) : null}
              <div>
                {t("certificateDifferences")}: {certificate.differences?.length ?? 0}
              </div>
              {app && canPayment ? (
                <Link href={appHref(app.id)} className="text-primary hover:underline">
                  {t("openApplication")}
                </Link>
              ) : null}
            </>
          ) : (
            <div>{t("journeyNotCertified")}</div>
          )}
        </StageCard>

        <StageCard
          number={7}
          title={t("journeyStageRetention")}
          state={retention ? t("journeyRetentionHeld") : t("journeyUnavailable")}
          tone={retention ? "ok" : "warn"}
        >
          {app ? (
            <>
              <div>
                {t("journeyRetentionAmount")}: {money(app.retentionAmount)}
              </div>
              {certificate ? (
                <div>
                  {t("journeyCertifiedRetention")}: {money(certificate.certifiedRetention)}
                </div>
              ) : null}
            </>
          ) : null}
          {retention ? (
            <>
              <div>
                {t("totalHeld")}: {money(retention.totalHeld)} · {t("currentBalance")}: {money(retention.currentBalance)}
              </div>
              <RecordId label={t("journeyContractId")} value={contractId} />
              {canRetention ? (
                <Link href={retentionHref} className="text-primary hover:underline">
                  {t("openRetention")}
                </Link>
              ) : null}
            </>
          ) : (
            <div>{t("journeyRetentionUnavailable")}</div>
          )}
          {app || certificate ? (
            appLedgerEntries.length > 0 ? (
              <div>
                {t("journeyRetentionLedgerHeld")}: {money(appLedgerHeldTotal)} · {appLedgerEntries.length}
              </div>
            ) : (
              <div>{t("journeyRetentionLedgerUnavailable")}</div>
            )
          ) : null}
        </StageCard>

        <StageCard
          number={8}
          title={t("journeyStageReceivable")}
          state={
            receivableLinked
              ? collectionState
                ? t(COLLECTION_STATE_KEYS[collectionState as keyof typeof COLLECTION_STATE_KEYS] ?? COLLECTION_STATE_KEYS.outstanding)
                : t("journeyReceivableLinked")
              : isCertifiedState
                ? t("journeyUnavailable")
                : t("journeyNotApplicable")
          }
          tone={receivableLinked ? "ok" : isCertifiedState ? "warn" : "neutral"}
        >
          {receivableLinked ? (
            <>
              <RecordId label={t("journeyReceivableId")} value={receivableId!} />
              {certificate ? <RecordId label={t("journeyCertificateId")} value={certificate.id} /> : null}
              {canCash ? (
                <Link href={receivablesHref} className="text-primary hover:underline">
                  {t("journeyOpenReceivables")}
                </Link>
              ) : null}
            </>
          ) : isCertifiedState ? (
            <>
              <div>{t("journeyReceivableUnavailable")}</div>
              {certificate ? <RecordId label={t("journeyCertificateId")} value={certificate.id} /> : null}
              {canCash ? (
                <Link href={receivablesHref} className="text-primary hover:underline">
                  {t("journeyOpenReceivables")}
                </Link>
              ) : null}
            </>
          ) : (
            <div>{t("journeyReceivableNotCertified")}</div>
          )}
        </StageCard>

        <StageCard
          number={9}
          title={t("journeyStageCollection")}
          state={
            receivableLinked && collectionState
              ? t(COLLECTION_STATE_KEYS[collectionState as keyof typeof COLLECTION_STATE_KEYS] ?? COLLECTION_STATE_KEYS.outstanding)
              : isCollectionState
                ? effectiveStatus
                : isCertifiedState
                  ? t("journeyUnavailable")
                  : t("journeyNotApplicable")
          }
          tone={
            receivableLinked && collectionState === "collected"
              ? "ok"
              : isCollectionState && effectiveStatus
                ? appTone(effectiveStatus)
                : isCertifiedState
                  ? "warn"
                  : "neutral"
          }
        >
          {receivableLinked ? (
            <>
              <div>
                {t("collectedAmount")}: {money(app?.receivedAmountBase)}
              </div>
              <div>
                {t("journeyCollectedDate")}: {date(app?.receivedDate)}
              </div>
              {app ? <RecordId label={t("journeyApplicationId")} value={app.id} /> : null}
              {canCash ? (
                <Link href={receivablesHref} className="text-primary hover:underline">
                  {t("journeyOpenReceivables")}
                </Link>
              ) : null}
            </>
          ) : isCertifiedState ? (
            <>
              <div>{t("journeyCollectionUnavailable")}</div>
              {app ? <RecordId label={t("journeyApplicationId")} value={app.id} /> : null}
              {canCash ? (
                <Link href={receivablesHref} className="text-primary hover:underline">
                  {t("journeyOpenReceivables")}
                </Link>
              ) : null}
            </>
          ) : (
            <div>{t("journeyCollectionNotCertified")}</div>
          )}
        </StageCard>
      </div>

      <div className="border-t border-border pt-4">
        <div className="mb-2 text-ui font-medium">{t("journeyHistoryTitle")}</div>
        {events.length === 0 ? (
          <div className="text-caption text-muted-foreground">{t("journeyHistoryEmpty")}</div>
        ) : (
          <WorkflowTimeline
            events={events.map((event) => ({
              id: event.key,
              title: event.label,
              timestamp: event.at ? date(event.at) : "",
              detail: event.detail ?? undefined,
              state: (event.key === "returned"
                ? "blocked"
                : event.key.startsWith("release-")
                  ? "inProgress"
                  : "completed") as SemanticState,
            }))}
          />
        )}
        <div className="mt-2 text-caption text-muted-foreground">{t("journeyHistoryNote")}</div>
      </div>
    </Card>
  );
}
