"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/features/auth/auth-provider";
import {
  listContracts,
  getContract,
  listContractVersions,
  listBoqItems,
  listBoqItemsPage,
  listBoqTree,
  listContractVariations,
  getVariation,
  listMeasurementSheets,
  getMeasurementSheetLines,
  listMeasurementSheetRevisions,
  createMeasurementSheet,
  updateMeasurementLine,
  verifyMeasurementSheet,
  reopenMeasurementSheet,
  applyMeasurementSuggestions,
  verifyMeasurementLine,
  signContract,
  startContract,
  suspendContract,
  resumeContract,
  completeContract,
  closeContract,
  terminateContract,
  listContractPaymentApplications,
  listPaymentApplicationsPage,
  listPaymentApplicationHistory,
  getPaymentApplication,
  getGuarantee,
  createPaymentApplication,
  updatePaymentApplicationHeader,
  replacePaymentApplicationDeductions,
  recalculatePaymentApplication,
  getPaymentApplicationReadiness,
  requestPaymentApplicationReview,
  approvePaymentApplicationReview,
  rejectPaymentApplicationReview,
  submitPaymentApplication,
  returnPaymentApplication,
  revisePaymentApplication,
  cancelPaymentApplication,
  recordPaymentApplicationCertification,
  getContractRetention,
  listContractRetentionLedger,
  requestRetentionRelease,
  approveRetentionRelease,
  rejectRetentionRelease,
  cancelRetentionRelease,
  type PaymentApplicationDetail,
  type PaymentApplicationDeductionInput,
  type CreatePaymentApplicationInput,
  type RecordPaymentApplicationCertificationInput,
  type MeasurementLine,
} from "./api";
import { contractKeys } from "./keys";

function useTenantId() {
  const { user } = useAuth();
  return user?.tenantId;
}

export function useContracts(projectId: string | undefined, status?: string) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: contractKeys.list(tenantId, projectId, status),
    queryFn: ({ signal }) => listContracts({ projectId, status }, signal),
    enabled: Boolean(tenantId),
  });
}

export function useContract(id: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: contractKeys.detail(tenantId, id ?? ""),
    queryFn: ({ signal }) => getContract(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

export function useBoqItems(contractId: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: [...contractKeys.detail(tenantId, contractId ?? ""), "boq", "flat"],
    queryFn: ({ signal }) => listBoqItems(contractId!, signal),
    enabled: Boolean(tenantId && contractId),
  });
}

export function useBoqItemsPage(
  contractId: string | undefined,
  params: { page: number; pageSize: number; search?: string },
) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: contractKeys.boqPage(tenantId, contractId ?? "", params.page, params.pageSize, params.search),
    queryFn: ({ signal }) => listBoqItemsPage(contractId!, params, signal),
    enabled: Boolean(tenantId && contractId),
  });
}

export function useContractVariations(contractId: string | undefined, status?: string) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: contractKeys.variations(tenantId, contractId ?? "", status),
    queryFn: ({ signal }) => listContractVariations(contractId!, { status }, signal),
    enabled: Boolean(tenantId && contractId),
  });
}

export function useVariation(id: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: contractKeys.variation(tenantId, id ?? ""),
    queryFn: ({ signal }) => getVariation(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

export function useBoqTree(contractId: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: [...contractKeys.detail(tenantId, contractId ?? ""), "boq-tree"],
    queryFn: ({ signal }) => listBoqTree(contractId!, signal),
    enabled: Boolean(tenantId && contractId),
  });
}

export function useMeasurementSheets(contractId: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: [...contractKeys.detail(tenantId, contractId ?? ""), "measurement-sheets"],
    queryFn: ({ signal }) => listMeasurementSheets(contractId!, signal),
    enabled: Boolean(tenantId && contractId),
  });
}

export function useMeasurementLines(sheetId: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: [...contractKeys.all(tenantId), "measurement-lines", sheetId ?? ""],
    queryFn: ({ signal }) => getMeasurementSheetLines(sheetId!, false, signal),
    enabled: Boolean(tenantId && sheetId),
  });
}

export function useMeasurementSheetRevisions(sheetId: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: [...contractKeys.all(tenantId), "measurement-revisions", sheetId ?? ""],
    queryFn: ({ signal }) => listMeasurementSheetRevisions(sheetId!, signal),
    enabled: Boolean(tenantId && sheetId),
  });
}

export function useCreateMeasurementSheet() {
  const qc = useQueryClient();
  const tenantId = useTenantId();
  return useMutation({
    mutationFn: ({ contractId, periodEnd }: { contractId: string; periodEnd: string }) =>
      createMeasurementSheet(contractId, periodEnd),
    onSuccess: (_created, { contractId }) => {
      qc.invalidateQueries({ queryKey: [...contractKeys.detail(tenantId, contractId), "measurement-sheets"] });
    },
  });
}

export function useUpdateMeasurementLine() {
  const qc = useQueryClient();
  return useMutation<
    MeasurementLine,
    Error,
    { sheetId: string; lineId: string; body: { currentQty: number; isCorrection?: boolean; correctionReason?: string | null; notes?: string | null } }
  >({
    mutationFn: ({ sheetId, lineId, body }: { sheetId: string; lineId: string; body: { currentQty: number; isCorrection?: boolean; correctionReason?: string | null; notes?: string | null } }) =>
      updateMeasurementLine(sheetId, lineId, body),
    onSuccess: (_updated: unknown, variables: { sheetId: string }) => {
      const sheetId = variables.sheetId;
      qc.invalidateQueries({
        predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("measurement-lines") && q.queryKey.includes(sheetId),
      });
    },
  });
}

export function useVerifyMeasurementSheet() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (sheetId: string) => verifyMeasurementSheet(sheetId),
    onSuccess: (_updated: unknown, sheetId: string) => {
      qc.invalidateQueries({
        predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("measurement-lines") && q.queryKey.includes(sheetId),
      });
      qc.invalidateQueries({
        predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("measurement-sheets"),
      });
    },
  });
}

export function useReopenMeasurementSheet() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (sheetId: string) => reopenMeasurementSheet(sheetId),
    onSuccess: (_updated: unknown, sheetId: string) => {
      qc.invalidateQueries({
        predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("measurement-lines") && q.queryKey.includes(sheetId),
      });
      qc.invalidateQueries({
        predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("measurement-sheets"),
      });
    },
  });
}

export function useContractPaymentApplications(contractId: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: [...contractKeys.detail(tenantId, contractId ?? ""), "payment-applications"],
    queryFn: ({ signal }) => listContractPaymentApplications(contractId!, signal),
    enabled: Boolean(tenantId && contractId),
  });
}

export function usePaymentApplications(params: {
  projectId?: string;
  contractId?: string;
  status?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}) {
  const tenantId = useTenantId();
  const page = params.page ?? 1;
  const pageSize = params.pageSize ?? 25;
  return useQuery({
    queryKey: contractKeys.paymentApplications(
      tenantId, params.projectId, params.contractId, params.status, params.search, page, pageSize,
    ),
    queryFn: ({ signal }) => listPaymentApplicationsPage({ ...params, page, pageSize }, signal),
    enabled: Boolean(tenantId),
  });
}

export function useGuarantee(id: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: contractKeys.guarantee(tenantId, id ?? ""),
    queryFn: ({ signal }) => getGuarantee(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

export function usePaymentApplication(id: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: contractKeys.paymentApplication(tenantId, id ?? ""),
    queryFn: ({ signal }) => getPaymentApplication(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

export function usePaymentApplicationHistory(id: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: [...contractKeys.paymentApplication(tenantId, id ?? ""), "history"],
    queryFn: ({ signal }) => listPaymentApplicationHistory(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}

export function usePaymentApplicationReadiness(id: string | undefined, enabled = true) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: [...contractKeys.paymentApplication(tenantId, id ?? ""), "readiness"],
    queryFn: ({ signal }) => getPaymentApplicationReadiness(id!, signal),
    enabled: Boolean(tenantId && id && enabled),
  });
}

function invalidatePaymentApplications(
  qc: ReturnType<typeof useQueryClient>,
  applicationId?: string,
) {
  qc.invalidateQueries({
    predicate: (q) =>
      Array.isArray(q.queryKey) &&
      (q.queryKey.includes("payment-applications") || q.queryKey.includes("payment-application")),
  });
  if (applicationId) {
    qc.invalidateQueries({ predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes(applicationId) });
  }
}

export function useCreatePaymentApplication() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ contractId, body }: { contractId: string; body: CreatePaymentApplicationInput }) =>
      createPaymentApplication(contractId, body),
    onSuccess: () => invalidatePaymentApplications(qc),
  });
}

export function useUpdatePaymentApplicationHeader() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({
      id,
      body,
      ifMatch,
    }: {
      id: string;
      body: { expectedCertificationDate: string | null; submissionChannel: string | null; acknowledgeOverBoq: boolean | null };
      ifMatch: string;
    }) => updatePaymentApplicationHeader(id, body, ifMatch),
    onSuccess: (_detail, { id }) => invalidatePaymentApplications(qc, id),
  });
}

export function useReplacePaymentApplicationDeductions() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({
      id,
      deductions,
      ifMatch,
    }: {
      id: string;
      deductions: PaymentApplicationDeductionInput[];
      ifMatch: string;
    }) => replacePaymentApplicationDeductions(id, deductions, ifMatch),
    onSuccess: (_detail, { id }) => invalidatePaymentApplications(qc, id),
  });
}

export function useRecalculatePaymentApplication() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ id, ifMatch }: { id: string; ifMatch: string }) =>
      recalculatePaymentApplication(id, ifMatch),
    onSuccess: (_detail, { id }) => invalidatePaymentApplications(qc, id),
  });
}

export function useRecordPaymentApplicationCertification() {
  const qc = useQueryClient();
  const tenantId = useTenantId();
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: RecordPaymentApplicationCertificationInput }) =>
      recordPaymentApplicationCertification(id, body),
    onSuccess: (certificate, { id }) => {
      invalidatePaymentApplications(qc, id);
      qc.invalidateQueries({ queryKey: [...contractKeys.detail(tenantId, certificate.contractId), "retention"] });
    },
  });
}

export type PaymentApplicationAction =
  | "requestReview"
  | "approveReview"
  | "rejectReview"
  | "submit"
  | "return"
  | "revise"
  | "cancel";

export function usePaymentApplicationAction() {
  const qc = useQueryClient();
  return useMutation<
    PaymentApplicationDetail,
    Error,
    {
      id: string;
      action: PaymentApplicationAction;
      comment?: string | null;
      reason?: string | null;
      submissionChannel?: string;
      expectedCertificationDate?: string | null;
    }
  >({
    mutationFn: ({ id, action, comment, reason, submissionChannel, expectedCertificationDate }) => {
      switch (action) {
        case "requestReview":
          return requestPaymentApplicationReview(id, comment);
        case "approveReview":
          return approvePaymentApplicationReview(id, comment);
        case "rejectReview":
          return rejectPaymentApplicationReview(id, comment);
        case "submit":
          return submitPaymentApplication(id, {
            submissionChannel: submissionChannel ?? "portal",
            expectedCertificationDate: expectedCertificationDate ?? null,
          });
        case "return":
          return returnPaymentApplication(id, reason ?? "");
        case "revise":
          return revisePaymentApplication(id, reason);
        case "cancel":
          return cancelPaymentApplication(id, reason);
      }
    },
    onSuccess: (_detail, { id }) => invalidatePaymentApplications(qc, id),
  });
}


export function useApplyMeasurementSuggestions() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ sheetId, lineIds }: { sheetId: string; lineIds?: string[] | null }) =>
      applyMeasurementSuggestions(sheetId, lineIds),
    onSuccess: (_lines, { sheetId }) => {
      qc.invalidateQueries({ predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("measurement-lines") && q.queryKey.includes(sheetId) });
    },
  });
}

export function useVerifyMeasurementLine() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: ({ sheetId, lineId }: { sheetId: string; lineId: string }) =>
      verifyMeasurementLine(sheetId, lineId),
    onSuccess: (_line, { sheetId }) => {
      qc.invalidateQueries({ predicate: (q) => Array.isArray(q.queryKey) && q.queryKey.includes("measurement-lines") && q.queryKey.includes(sheetId) });
    },
  });
}

export function useContractAction() {
  const qc = useQueryClient();
  const tenantId = useTenantId();
  return useMutation({
    mutationFn: async ({ id, action, payload }: { id: string; action: string; payload?: unknown }) => {
      switch (action) {
        case "sign":
          return signContract(id, payload as { signedDate: string; boqMismatchAcknowledged?: boolean; boqMismatchReason?: string | null });
        case "start":
          return startContract(id);
        case "suspend":
          return suspendContract(id, (payload as { reason?: string | null } | undefined)?.reason);
        case "resume":
          return resumeContract(id);
        case "complete":
          return completeContract(id);
        case "close":
          return closeContract(id);
        case "terminate":
          return terminateContract(id, (payload as { reason: string }).reason);
        default:
          throw new Error(`Unknown contract action: ${action}`);
      }
    },
    onSuccess: (_updated, { id }) => {
      qc.invalidateQueries({ queryKey: contractKeys.detail(tenantId, id) });
      qc.invalidateQueries({ queryKey: contractKeys.lists(tenantId) });
    },
  });
}


export function useContractRetention(contractId: string | undefined, enabled = true) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: [...contractKeys.detail(tenantId, contractId ?? ""), "retention"],
    queryFn: ({ signal }) => getContractRetention(contractId!, signal),
    enabled: Boolean(tenantId && contractId && enabled),
  });
}

export function useContractRetentionLedger(contractId: string | undefined, enabled = true) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: [...contractKeys.detail(tenantId, contractId ?? ""), "retention", "ledger"],
    queryFn: ({ signal }) => listContractRetentionLedger(contractId!, signal),
    enabled: Boolean(tenantId && contractId && enabled),
  });
}

export type RetentionReleaseAction = "request" | "approve" | "reject" | "cancel";

export function useRetentionReleaseAction() {
  const qc = useQueryClient();
  const tenantId = useTenantId();
  return useMutation<
    unknown,
    Error,
    {
      contractId: string;
      releaseId?: string;
      action: RetentionReleaseAction;
      stage?: string;
      requestedAmount?: number;
      approvedAmount?: number | null;
      reason?: string | null;
      note?: string | null;
    }
  >({
    mutationFn: ({
      contractId,
      releaseId,
      action,
      stage,
      requestedAmount,
      approvedAmount,
      reason,
      note,
    }) => {
      switch (action) {
        case "request":
          return requestRetentionRelease(contractId, {
            stage: stage ?? "",
            requestedAmount: requestedAmount ?? 0,
            note: note ?? null,
          });
        case "approve":
          return approveRetentionRelease(releaseId ?? "", { approvedAmount: approvedAmount ?? null, reason: reason ?? null });
        case "reject":
          return rejectRetentionRelease(releaseId ?? "", reason ?? "");
        case "cancel":
          return cancelRetentionRelease(releaseId ?? "", reason ?? "");
      }
    },
    onSuccess: (_data, { contractId }) => {
      qc.invalidateQueries({ queryKey: [...contractKeys.detail(tenantId, contractId), "retention"] });
      qc.invalidateQueries({ queryKey: [...contractKeys.detail(tenantId, contractId), "retention", "ledger"] });
    },
  });
}

export function useContractVersions(id: string | undefined) {
  const tenantId = useTenantId();
  return useQuery({
    queryKey: contractKeys.versions(tenantId, id ?? ""),
    queryFn: ({ signal }) => listContractVersions(id!, signal),
    enabled: Boolean(tenantId && id),
  });
}