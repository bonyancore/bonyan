import { apiRequest } from "@/lib/api/client";
import { openapiRequest } from "@/lib/api/openapi";

export interface ContractSummary {
  id: string;
  contractNumber: string;
  projectId: string;
  clientPartyId: string;
  title: string;
  contractType: string;
  status: string;
  currency: string;
  originalContractValue: number | null;
  currentContractValue: number | null;
  signedDate: string | null;
  createdAt: string;
  rowVersion: number;
}

export interface ContractVersion {
  id: string;
  contractId: string;
  version: number;
  supersedesId: string | null;
  isCurrent: boolean;
  changeReason: string | null;
  status: string;
  contractValue: number | null;
  startDate: string;
  completionDate: string;
  defectsLiabilityMonths: number;
  paymentTermsDays: number;
  applicationCycleDay: number | null;
  advancePct: number | null;
  advanceRecoveryPct: number | null;
  retentionPct: number | null;
  retentionCapPct: number | null;
  vatTaxCodeId: string;
  vatRatePct: number | null;
  certificateRoundingScale: number;
  latePenaltyPctPerWeek: number | null;
  latePenaltyCapPct: number | null;
  voCumulativeAlertPct: number | null;
  signedAt: string | null;
  signedBy: string | null;
  termsJson: string | null;
  rowVersion: number;
  retentionReleaseRules?: { id: string; stage: string; releasePctOfHeld: number; requiresNoOpenCriticalPunch: boolean; dlpMonthsAfter: number | null }[] | null;
}

export interface ContractDetail {
  id: string;
  contractNumber: string;
  projectId: string;
  clientPartyId: string;
  title: string;
  contractType: string;
  status: string;
  currentVersionId: string | null;
  externalRef: string | null;
  currency: string;
  signedDate: string | null;
  closedDate: string | null;
  originalContractValue: number | null;
  currentContractValue: number | null;
  importBatchId: string | null;
  currentVersion: ContractVersion | null;
  versions: ContractVersion[] | null;
  rowVersion: number;
}

export async function listContracts(
  params: { projectId?: string; status?: string },
  signal?: AbortSignal,
): Promise<ContractSummary[]> {
  const res = await openapiRequest("/api/v1/contracts", "get", {
    query: params,
    signal,
  });
  const data = (res.data as unknown) as ContractSummary[] | { items?: ContractSummary[] } | null;
  if (Array.isArray(data)) return data;
  if (data && Array.isArray((data as { items?: ContractSummary[] }).items)) {
    return (data as { items: ContractSummary[] }).items;
  }
  return [];
}

export async function getContract(id: string, signal?: AbortSignal): Promise<ContractDetail> {
  const res = await openapiRequest("/api/v1/contracts/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as ContractDetail;
}

export interface BoqItem {
  id: string;
  contractId: string;
  parentId: string | null;
  itemNo: string;
  kind: string;
  descriptionAr: string | null;
  descriptionEn: string | null;
  unitCode: string | null;
  originalQty: number;
  currentQty: number;
  originalRate: number | null;
  currentRate: number | null;
  originalAmount: number | null;
  currentAmount: number | null;
  workPackageId: string | null;
  costCodeId: string | null;
  sortOrder: number;
  rowVersion: number;
}

export interface BoqItemPage {
  items: BoqItem[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export async function listBoqItemsPage(
  contractId: string,
  params: { page: number; pageSize: number; search?: string },
  signal?: AbortSignal,
): Promise<BoqItemPage> {
  const res = await openapiRequest("/api/v1/contracts/{contractId}/boq-items", "get", {
    pathParams: { contractId },
    query: {
      view: "flat",
      page: params.page,
      pageSize: params.pageSize,
      search: params.search || undefined,
    },
    signal,
  });
  const data = (res.data as unknown) as BoqItemPage | BoqItem[] | null;
  if (Array.isArray(data)) {
    const start = (params.page - 1) * params.pageSize;
    const items = data.slice(start, start + params.pageSize);
    return { items, page: params.page, pageSize: params.pageSize, totalCount: data.length };
  }
  if (data && Array.isArray(data.items)) return data;
  return { items: [], page: params.page, pageSize: params.pageSize, totalCount: 0 };
}

export interface BoqTreeNode {
  item: BoqItem;
  children: BoqTreeNode[];
}

export async function listBoqItems(
  contractId: string,
  signal?: AbortSignal,
): Promise<BoqItem[]> {
  const res = await openapiRequest("/api/v1/contracts/{contractId}/boq-items", "get", {
    pathParams: { contractId },
    query: { view: "flat" },
    signal,
  });
  const data = (res.data as unknown) as BoqItem[] | { items?: BoqItem[] } | null;
  if (Array.isArray(data)) return data;
  if (data && Array.isArray((data as { items?: BoqItem[] }).items)) {
    return (data as { items: BoqItem[] }).items;
  }
  return [];
}

export async function listBoqTree(
  contractId: string,
  signal?: AbortSignal,
): Promise<BoqTreeNode[]> {
  const res = await openapiRequest("/api/v1/contracts/{contractId}/boq-items", "get", {
    pathParams: { contractId },
    query: { view: "tree" },
    signal,
  });
  const data = (res.data as unknown) as BoqTreeNode[] | { items?: BoqTreeNode[] } | null;
  if (Array.isArray(data)) return data;
  if (data && Array.isArray((data as { items?: BoqTreeNode[] }).items)) {
    return (data as { items: BoqTreeNode[] }).items;
  }
  return [];
}

export interface MeasurementSheet {
  id: string;
  tenantId: string;
  contractId: string;
  sheetNumber: string;
  periodNo: number;
  periodStart: string;
  periodEnd: string;
  status: string;
  verifiedBy: string | null;
  verifiedAt: string | null;
  lockedByApplicationId: string | null;
  rowVersion: number;
  lines?: MeasurementLine[] | null;
}

export interface MeasurementSheetRevision {
  id: string;
  sheetId: string;
  action: string;
  actorId: string | null;
  occurredAt: string;
  previousStatus: string | null;
  newStatus: string | null;
  details: string | null;
}

export interface MeasurementLine {
  id: string;
  sheetId: string;
  boqItemId: string;
  itemNo: string;
  descriptionAr: string | null;
  descriptionEn: string | null;
  unitCode: string;
  previousQty: number;
  currentQty: number;
  cumulativeQty: number;
  suggestedQty: number | null;
  sourceFactIds: string[] | null;
  isCorrection: boolean;
  correctionReason: string | null;
  isVerified: boolean;
  overBoq: boolean;
  notes: string | null;
  rowVersion: number;
}

export async function listMeasurementSheets(contractId: string, signal?: AbortSignal): Promise<MeasurementSheet[]> {
  const res = await openapiRequest("/api/v1/contracts/{contractId}/measurement-sheets", "get", {
    pathParams: { contractId },
    signal,
  });
  const data = (res.data as unknown) as MeasurementSheet[] | { items?: MeasurementSheet[] } | null;
  if (Array.isArray(data)) return data;
  if (data && Array.isArray((data as { items?: MeasurementSheet[] }).items)) {
    return (data as { items: MeasurementSheet[] }).items;
  }
  return [];
}

export async function listMeasurementSheetRevisions(sheetId: string, signal?: AbortSignal): Promise<MeasurementSheetRevision[]> {
  const res = await openapiRequest("/api/v1/measurement-sheets/{sheetId}/revisions", "get", {
    pathParams: { sheetId },
    signal,
  });
  const data = (res.data as unknown) as MeasurementSheetRevision[] | { items?: MeasurementSheetRevision[] } | null;
  if (Array.isArray(data)) return data;
  if (data && Array.isArray((data as { items?: MeasurementSheetRevision[] }).items)) {
    return (data as { items: MeasurementSheetRevision[] }).items;
  }
  return [];
}

export async function getMeasurementSheetLines(sheetId: string, overBoqOnly = false, signal?: AbortSignal): Promise<MeasurementLine[]> {
  const res = await openapiRequest("/api/v1/measurement-sheets/{sheetId}/lines", "get", {
    pathParams: { sheetId },
    query: { overBoqOnly },
    signal,
  });
  const data = (res.data as unknown) as MeasurementLine[] | { items?: MeasurementLine[] } | null;
  if (Array.isArray(data)) return data;
  if (data && Array.isArray((data as { items?: MeasurementLine[] }).items)) {
    return (data as { items: MeasurementLine[] }).items;
  }
  return [];
}

export async function createMeasurementSheet(contractId: string, periodEnd: string, signal?: AbortSignal): Promise<MeasurementSheet> {
  const res = await openapiRequest("/api/v1/contracts/{contractId}/measurement-sheets", "post", {
    pathParams: { contractId },
    body: { periodEnd },
    signal,
  });
  return res.data as unknown as MeasurementSheet;
}

export async function updateMeasurementLine(
  sheetId: string,
  lineId: string,
  body: { currentQty: number; isCorrection?: boolean; correctionReason?: string | null; notes?: string | null },
  signal?: AbortSignal,
): Promise<MeasurementLine> {
  const res = await openapiRequest("/api/v1/measurement-sheets/{sheetId}/lines/{lineId}", "patch", {
    pathParams: { sheetId, lineId },
    body: {
      currentQty: body.currentQty,
      isCorrection: body.isCorrection ?? false,
      correctionReason: body.correctionReason ?? null,
      notes: body.notes ?? null,
    },
    signal,
  });
  return res.data as unknown as MeasurementLine;
}

export async function verifyMeasurementSheet(sheetId: string, signal?: AbortSignal): Promise<MeasurementSheet> {
  const res = await openapiRequest("/api/v1/measurement-sheets/{sheetId}/verify", "post", {
    pathParams: { sheetId },
    body: {},
    signal,
  });
  return res.data as unknown as MeasurementSheet;
}

export async function reopenMeasurementSheet(sheetId: string, signal?: AbortSignal): Promise<MeasurementSheet> {
  const res = await openapiRequest("/api/v1/measurement-sheets/{sheetId}/reopen", "post", {
    pathParams: { sheetId },
    signal,
  });
  return res.data as unknown as MeasurementSheet;
}

export async function applyMeasurementSuggestions(sheetId: string, lineIds?: string[] | null, signal?: AbortSignal): Promise<MeasurementLine[]> {
  const res = await openapiRequest("/api/v1/measurement-sheets/{sheetId}/apply-suggestions", "post", {
    pathParams: { sheetId },
    body: { lineIds: lineIds ?? null },
    signal,
  });
  const data = (res.data as unknown) as MeasurementLine[] | { items?: MeasurementLine[] } | null;
  if (Array.isArray(data)) return data;
  if (data && Array.isArray((data as { items?: MeasurementLine[] }).items)) {
    return (data as { items: MeasurementLine[] }).items;
  }
  return [];
}

export async function verifyMeasurementLine(sheetId: string, lineId: string, signal?: AbortSignal): Promise<MeasurementLine> {
  const res = await openapiRequest("/api/v1/measurement-sheets/{sheetId}/lines/{lineId}/verify", "post", {
    pathParams: { sheetId, lineId },
    signal,
  });
  return res.data as unknown as MeasurementLine;
}

export async function signContract(id: string, body: { signedDate: string; boqMismatchAcknowledged?: boolean; boqMismatchReason?: string | null }, signal?: AbortSignal): Promise<ContractDetail> {
  const res = await openapiRequest("/api/v1/contracts/{id}/sign", "post", {
    pathParams: { id },
    body: { signedDate: body.signedDate, boqMismatchAcknowledged: body.boqMismatchAcknowledged ?? false, boqMismatchReason: body.boqMismatchReason ?? null },
    signal,
  });
  return res.data as unknown as ContractDetail;
}

export async function startContract(id: string, signal?: AbortSignal): Promise<ContractDetail> {
  const res = await openapiRequest("/api/v1/contracts/{id}/start", "post", { pathParams: { id }, signal });
  return res.data as unknown as ContractDetail;
}

export async function suspendContract(id: string, reason?: string | null, signal?: AbortSignal): Promise<ContractDetail> {
  const res = await openapiRequest("/api/v1/contracts/{id}/suspend", "post", { pathParams: { id }, body: { reason: reason ?? null }, signal });
  return res.data as unknown as ContractDetail;
}

export async function resumeContract(id: string, signal?: AbortSignal): Promise<ContractDetail> {
  const res = await openapiRequest("/api/v1/contracts/{id}/resume", "post", { pathParams: { id }, signal });
  return res.data as unknown as ContractDetail;
}

export async function completeContract(id: string, signal?: AbortSignal): Promise<ContractDetail> {
  const res = await openapiRequest("/api/v1/contracts/{id}/complete", "post", { pathParams: { id }, signal });
  return res.data as unknown as ContractDetail;
}

export async function closeContract(id: string, signal?: AbortSignal): Promise<ContractDetail> {
  const res = await openapiRequest("/api/v1/contracts/{id}/close", "post", { pathParams: { id }, signal });
  return res.data as unknown as ContractDetail;
}

export async function terminateContract(id: string, reason: string, signal?: AbortSignal): Promise<ContractDetail> {
  const res = await openapiRequest("/api/v1/contracts/{id}/terminate", "post", { pathParams: { id }, body: { reason }, signal });
  return res.data as unknown as ContractDetail;
}

export interface PaymentApplicationHistory {
  id: string;
  applicationId: string;
  action: string;
  actorId: string | null;
  occurredAt: string;
  previousStatus: string | null;
  newStatus: string | null;
  details: string | null;
}

export async function listPaymentApplicationHistory(applicationId: string, signal?: AbortSignal): Promise<PaymentApplicationHistory[]> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/history", "get", {
    pathParams: { applicationId },
    signal,
  });
  const data = (res.data as unknown) as PaymentApplicationHistory[] | { items?: PaymentApplicationHistory[] } | null;
  if (Array.isArray(data)) return data;
  if (data && Array.isArray((data as { items?: PaymentApplicationHistory[] }).items)) {
    return (data as { items: PaymentApplicationHistory[] }).items;
  }
  return [];
}

export interface PaymentApplicationPage {
  items: PaymentApplicationSummary[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface VariationOrder {
  id: string;
  variationNumber: string;
  contractId: string;
  projectId: string;
  title: string;
  description: string | null;
  variationType: string;
  status: string;
  estimatedAmount: number | null;
  approvedAmount: number | null;
  currency: string;
  timeImpactDays: number | null;
  boqItemId: string | null;
  referenceDoc: string | null;
  submittedBy: string | null;
  submittedAt: string | null;
  decidedBy: string | null;
  decidedAt: string | null;
  decisionReason: string | null;
  createdAt: string;
  rowVersion: number;
}

export interface VariationOrderListResponse {
  items: VariationOrder[];
  pendingExposureAmount: number | null;
  approvedTotalAmount: number | null;
}

export async function listAllVariations(
  params?: { projectId?: string; status?: string },
  signal?: AbortSignal,
): Promise<VariationOrderListResponse> {
  const res = await openapiRequest("/api/v1/variations", "get", {
    query: {
      projectId: params?.projectId,
      "filter[status]": params?.status,
    },
    signal,
  });
  const data = (res.data as unknown) as VariationOrderListResponse | VariationOrder[] | null;
  if (Array.isArray(data)) return { items: data, pendingExposureAmount: null, approvedTotalAmount: null };
  if (data && Array.isArray(data.items)) return data;
  return { items: [], pendingExposureAmount: null, approvedTotalAmount: null };
}

export async function listContractVariations(
  contractId: string,
  params?: { status?: string },
  signal?: AbortSignal,
): Promise<VariationOrderListResponse> {
  const res = await openapiRequest("/api/v1/contracts/{contractId}/variations", "get", {
    pathParams: { contractId },
    query: { "filter[status]": params?.status },
    signal,
  });
  const data = (res.data as unknown) as VariationOrderListResponse | VariationOrder[] | null;
  if (Array.isArray(data)) return { items: data, pendingExposureAmount: null, approvedTotalAmount: null };
  if (data && Array.isArray(data.items)) return data;
  return { items: [], pendingExposureAmount: null, approvedTotalAmount: null };
}

export async function getVariation(id: string, signal?: AbortSignal): Promise<VariationOrder> {
  const res = await openapiRequest("/api/v1/variations/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as VariationOrder;
}

export async function createVariation(
  contractId: string,
  body: {
    title: string;
    description: string | null;
    variationType: string;
    estimatedAmount: number;
    timeImpactDays?: number | null;
    boqItemId?: string | null;
    referenceDoc?: string | null;
  },
): Promise<VariationOrder> {
  const res = await openapiRequest("/api/v1/contracts/{contractId}/variations", "post", {
    pathParams: { contractId },
    body,
  });
  return res.data as unknown as VariationOrder;
}

export async function updateVariation(
  id: string,
  body: {
    title?: string | null;
    description?: string | null;
    variationType?: string | null;
    estimatedAmount?: number | null;
    timeImpactDays?: number | null;
    boqItemId?: string | null;
    referenceDoc?: string | null;
  },
  ifMatch: string,
): Promise<VariationOrder> {
  const res = await openapiRequest("/api/v1/variations/{id}", "patch", {
    pathParams: { id },
    body,
    ifMatch,
  });
  return res.data as unknown as VariationOrder;
}

export async function submitVariation(id: string, ifMatch: string): Promise<VariationOrder> {
  const res = await openapiRequest("/api/v1/variations/{id}/submit", "post", {
    pathParams: { id },
    ifMatch,
  });
  return res.data as unknown as VariationOrder;
}

export async function approveVariation(
  id: string,
  body: { approvedAmount?: number | null; reason?: string | null },
  ifMatch: string,
): Promise<VariationOrder> {
  const res = await openapiRequest("/api/v1/variations/{id}/approve", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
  return res.data as unknown as VariationOrder;
}

export async function rejectVariation(
  id: string,
  body: { reason: string },
  ifMatch: string,
): Promise<VariationOrder> {
  const res = await openapiRequest("/api/v1/variations/{id}/reject", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
  return res.data as unknown as VariationOrder;
}

export interface PaymentApplicationSummary {
  id: string;
  contractId: string;
  projectId: string;
  applicationNumber: string;
  revisionNo: number;
  periodNo: number;
  periodStart: string;
  periodEnd: string;
  status: string;
  currency: string;
  grossAmount: number | null;
  netAmount: number | null;
  payableAmount: number | null;
  deductionsTotal: number | null;
  submittedAt: string | null;
  expectedCertificationDate: string | null;
  certificateNumber: string | null;
  certifiedDate: string | null;
  certifiedPayable: number | null;
  certificateDifferenceGross: number | null;
  certificateDifferencePayable: number | null;
  rowVersion: number;
  receivableId: string | null;
  receivableReceived: boolean | null;
  receivedDate: string | null;
  receivedAmountBase: number | null;
  collectionState: string | null;
}

export interface PaymentApplicationLine {
  id: string;
  applicationId: string;
  boqItemId: string;
  workPackageId: string;
  unitCode: string;
  previousQty: number;
  currentQty: number;
  cumulativeQty: number;
  rate: number | null;
  previousAmount: number | null;
  currentAmount: number | null;
  cumulativeAmount: number | null;
  boqQty: number;
  overBoq: boolean;
  progressVerified: boolean;
}

export interface PaymentApplicationDeduction {
  id: string;
  applicationId: string;
  deductionType: string;
  description: string;
  amount: number | null;
  referenceDocumentId: string | null;
  taxCodeId: string | null;
}

export interface CertificateDifference {
  id: string;
  certificateId: string;
  scope: string;
  applicationLineId: string | null;
  submittedAmount: number | null;
  certifiedAmount: number | null;
  differenceAmount: number | null;
  reasonCode: string;
  explanation: string | null;
  disputeStatus: string;
  resolvedInApplicationId: string | null;
}

export interface PaymentApplicationCertificate {
  id: string;
  applicationId: string;
  contractId: string;
  projectId: string;
  certificateNumber: string;
  externalRef: string | null;
  certifiedDate: string;
  receivedDate: string;
  dueDate: string;
  certifiedWorkTotal: number | null;
  certifiedVariationTotal: number | null;
  certifiedGross: number | null;
  certifiedAdvanceRecovery: number | null;
  certifiedRetention: number | null;
  certifiedDeductions: number | null;
  certifiedNet: number | null;
  certifiedVat: number | null;
  certifiedPayable: number | null;
  differenceGross: number | null;
  differencePayable: number | null;
  certifiedPdfFileId: string | null;
  recordedBy: string;
  differences?: CertificateDifference[] | null;
}

export interface PaymentApplicationDetail extends PaymentApplicationSummary {
  measurementSheetId: string;
  periodWorkTotal: number | null;
  variationTotal: number | null;
  advanceRecoveryAmount: number | null;
  retentionAmount: number | null;
  deductionsTotal: number | null;
  vatRatePct: number | null;
  vatAmount: number | null;
  cumulativeWorkToDate: number;
  previousCertifiedGross: number | null;
  calcFormulaVersion: string;
  calcInputsJson: string | null;
  calcAt: string;
  preparedBy: string;
  reviewedBy: string | null;
  reviewedAt: string | null;
  submittedBy: string | null;
  submissionChannel: string | null;
  returnedReason: string | null;
  approvalInstanceId: string | null;
  isOverBoqAcknowledged: boolean;
  supersedesId: string | null;
  lines?: PaymentApplicationLine[] | null;
  deductions?: PaymentApplicationDeduction[] | null;
  certificate?: PaymentApplicationCertificate | null;
}

export async function listPaymentApplicationsPage(
  params: {
    contractId?: string;
    projectId?: string;
    status?: string;
    search?: string;
    page?: number;
    pageSize?: number;
  },
  signal?: AbortSignal,
): Promise<PaymentApplicationPage> {
  const page = params.page ?? 1;
  const pageSize = params.pageSize ?? 25;
  const res = await openapiRequest("/api/v1/payment-applications", "get", {
    query: {
      contractId: params.contractId,
      projectId: params.projectId,
      status: params.status,
      search: params.search || undefined,
      page,
      pageSize,
    },
    signal,
  });
  const data = (res.data as unknown) as
    | PaymentApplicationPage
    | PaymentApplicationSummary[]
    | { items?: PaymentApplicationSummary[] }
    | null;
  if (Array.isArray(data)) {
    return { items: data, page, pageSize, totalCount: data.length };
  }
  if (data && Array.isArray((data as { items?: PaymentApplicationSummary[] }).items)) {
    const items = (data as { items: PaymentApplicationSummary[] }).items;
    const record = data as Partial<PaymentApplicationPage>;
    return {
      items,
      page: record.page ?? page,
      pageSize: record.pageSize ?? pageSize,
      totalCount: record.totalCount ?? items.length,
    };
  }
  return { items: [], page, pageSize, totalCount: 0 };
}

export async function listPaymentApplications(
  params: { contractId?: string; projectId?: string; status?: string; search?: string; page?: number; pageSize?: number },
  signal?: AbortSignal,
): Promise<PaymentApplicationSummary[]> {
  const page = await listPaymentApplicationsPage(params, signal);
  return page.items;
}

export async function listContractPaymentApplications(contractId: string, signal?: AbortSignal): Promise<PaymentApplicationSummary[]> {
  const page = await listPaymentApplicationsPage({ contractId, page: 1, pageSize: 100 }, signal);
  return page.items;
}

export async function getPaymentApplication(applicationId: string, signal?: AbortSignal): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}", "get", {
    pathParams: { applicationId },
    query: { expand: "lines,deductions,certificate" },
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export interface PaymentApplicationDeductionInput {
  deductionType: string;
  description: string;
  amount: number;
  referenceDocumentId?: string | null;
  taxCodeId?: string | null;
}

export interface CreatePaymentApplicationInput {
  measurementSheetId: string;
  skipSequence?: boolean;
  skipSequenceReason?: string | null;
  deductions?: PaymentApplicationDeductionInput[] | null;
}

export interface PaymentApplicationReadiness {
  unverifiedLineIds: string[];
  overBoqLineIds: string[];
  isOverBoqAcknowledged: boolean;
  isReadyForReview: boolean;
}

export interface CertificateDifferenceInput {
  scope: string;
  applicationLineId: string | null;
  submittedAmount: number;
  certifiedAmount: number;
  reasonCode: string;
  explanation?: string | null;
  disputeStatus: string;
}

export interface RecordPaymentApplicationCertificationInput {
  certifiedDate: string;
  receivedDate: string;
  certifiedWorkTotal: number;
  certifiedVariationTotal: number;
  certifiedGross: number;
  certifiedAdvanceRecovery: number;
  certifiedRetention: number;
  certifiedDeductions: number;
  certifiedNet: number;
  certifiedVat: number;
  certifiedPayable: number;
  externalRef?: string | null;
  certifiedPdfFileId?: string | null;
  differences?: CertificateDifferenceInput[] | null;
}

export async function createPaymentApplication(
  contractId: string,
  body: CreatePaymentApplicationInput,
  signal?: AbortSignal,
): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/contracts/{contractId}/payment-applications", "post", {
    pathParams: { contractId },
    body: {
      measurementSheetId: body.measurementSheetId,
      skipSequence: body.skipSequence ?? false,
      skipSequenceReason: body.skipSequenceReason ?? null,
      deductions: body.deductions ?? null,
    },
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export async function updatePaymentApplicationHeader(
  applicationId: string,
  body: { expectedCertificationDate: string | null; submissionChannel: string | null; acknowledgeOverBoq: boolean | null },
  ifMatch: string,
  signal?: AbortSignal,
): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}", "patch", {
    pathParams: { applicationId },
    body,
    ifMatch,
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export async function replacePaymentApplicationDeductions(
  applicationId: string,
  deductions: PaymentApplicationDeductionInput[],
  ifMatch: string,
  signal?: AbortSignal,
): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/deductions", "put", {
    pathParams: { applicationId },
    body: { deductions },
    ifMatch,
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export async function recalculatePaymentApplication(
  applicationId: string,
  ifMatch: string,
  signal?: AbortSignal,
): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/recalculate", "post", {
    pathParams: { applicationId },
    ifMatch,
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export async function getPaymentApplicationReadiness(
  applicationId: string,
  signal?: AbortSignal,
): Promise<PaymentApplicationReadiness> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/readiness", "get", {
    pathParams: { applicationId },
    signal,
  });
  return res.data as unknown as PaymentApplicationReadiness;
}

export async function requestPaymentApplicationReview(
  applicationId: string,
  note?: string | null,
  signal?: AbortSignal,
): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/request-review", "post", {
    pathParams: { applicationId },
    body: { note: note ?? null },
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export async function approvePaymentApplicationReview(
  applicationId: string,
  comment?: string | null,
  signal?: AbortSignal,
): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/approve-review", "post", {
    pathParams: { applicationId },
    body: { comment: comment ?? null },
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export async function rejectPaymentApplicationReview(
  applicationId: string,
  comment?: string | null,
  signal?: AbortSignal,
): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/reject-review", "post", {
    pathParams: { applicationId },
    body: { comment: comment ?? null },
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export async function submitPaymentApplication(
  applicationId: string,
  body: { submissionChannel: string; expectedCertificationDate?: string | null },
  signal?: AbortSignal,
): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/submit", "post", {
    pathParams: { applicationId },
    body: {
      submissionChannel: body.submissionChannel,
      expectedCertificationDate: body.expectedCertificationDate ?? null,
    },
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export async function returnPaymentApplication(
  applicationId: string,
  reason: string,
  signal?: AbortSignal,
): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/return", "post", {
    pathParams: { applicationId },
    body: { reason },
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export async function revisePaymentApplication(
  applicationId: string,
  reason?: string | null,
  signal?: AbortSignal,
): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/revise", "post", {
    pathParams: { applicationId },
    body: { reason: reason ?? null },
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export async function cancelPaymentApplication(
  applicationId: string,
  reason?: string | null,
  signal?: AbortSignal,
): Promise<PaymentApplicationDetail> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/cancel", "post", {
    pathParams: { applicationId },
    body: { reason: reason ?? null },
    signal,
  });
  return res.data as unknown as PaymentApplicationDetail;
}

export async function recordPaymentApplicationCertification(
  applicationId: string,
  body: RecordPaymentApplicationCertificationInput,
  signal?: AbortSignal,
): Promise<PaymentApplicationCertificate> {
  const res = await openapiRequest("/api/v1/payment-applications/{applicationId}/record-certification", "post", {
    pathParams: { applicationId },
    body: {
      certifiedDate: body.certifiedDate,
      receivedDate: body.receivedDate,
      certifiedWorkTotal: body.certifiedWorkTotal,
      certifiedVariationTotal: body.certifiedVariationTotal,
      certifiedGross: body.certifiedGross,
      certifiedAdvanceRecovery: body.certifiedAdvanceRecovery,
      certifiedRetention: body.certifiedRetention,
      certifiedDeductions: body.certifiedDeductions,
      certifiedNet: body.certifiedNet,
      certifiedVat: body.certifiedVat,
      certifiedPayable: body.certifiedPayable,
      externalRef: body.externalRef ?? null,
      certifiedPdfFileId: body.certifiedPdfFileId ?? null,
      differences: body.differences ?? null,
    },
    signal,
  });
  return res.data as unknown as PaymentApplicationCertificate;
}

export interface RetentionStageSummary {
  stage: string;
  pct: number | null;
  releasedAmount: number | null;
  releasableAmount: number | null;
  gateMet: boolean;
  openCriticalPunch: number | null;
  requiresNoOpenCriticalPunch: boolean;
  dlpMonthsAfter: number | null;
  handoverCompletedOn: string | null;
  dlpEligibleOn: string | null;
  activeReleaseId: string | null;
  activeReleaseStatus: string | null;
}

export interface RetentionRelease {
  id: string;
  contractId: string;
  projectId: string;
  releaseNumber: string;
  stage: string;
  requestedAmount: number | null;
  approvedAmount: number | null;
  status: string;
  gateSnapshotJson: string;
  expectedReceiptDate: string | null;
  approvalInstanceId: string | null;
  requestedBy: string;
  requestedAt: string;
  decidedBy: string | null;
  decidedAt: string | null;
  decisionReason: string | null;
  note: string | null;
  rowVersion: number;
  receivableId: string | null;
  receivableReceived: boolean | null;
  receivedDate: string | null;
  receivedAmountBase: number | null;
  collectionState: string | null;
}

export interface RetentionLedgerEntry {
  id: string;
  contractId: string;
  entryType: string;
  amount: number | null;
  balanceAfter: number | null;
  applicationId: string | null;
  releaseId: string | null;
  entryDate: string;
  reversesEntryId: string | null;
  createdAt: string;
  createdBy: string | null;
}

export interface RetentionSummary {
  contractId: string;
  projectId: string;
  currency: string;
  totalHeld: number | null;
  totalReleased: number | null;
  currentBalance: number | null;
  stages: RetentionStageSummary[];
  releases: RetentionRelease[];
  ledger?: RetentionLedgerEntry[] | null;
}

export async function listContractRetentionLedger(contractId: string, signal?: AbortSignal): Promise<RetentionLedgerEntry[]> {
  const res = await openapiRequest("/api/v1/contracts/{id}/retention/ledger", "get", {
    pathParams: { id: contractId },
    signal,
  });
  const data = (res.data as unknown) as RetentionLedgerEntry[] | { items?: RetentionLedgerEntry[] } | null;
  if (Array.isArray(data)) return data;
  if (data && Array.isArray((data as { items?: RetentionLedgerEntry[] }).items)) {
    return (data as { items: RetentionLedgerEntry[] }).items;
  }
  return [];
}

export async function getContractRetention(contractId: string, signal?: AbortSignal): Promise<RetentionSummary> {
  const res = await openapiRequest("/api/v1/contracts/{id}/retention", "get", {
    pathParams: { id: contractId },
    signal,
  });
  return res.data as unknown as RetentionSummary;
}

export async function requestRetentionRelease(
  contractId: string,
  body: { stage: string; requestedAmount: number; note?: string | null },
  signal?: AbortSignal,
): Promise<RetentionRelease> {
  const res = await openapiRequest("/api/v1/contracts/{id}/retention-releases", "post", {
    pathParams: { id: contractId },
    body: { stage: body.stage, requestedAmount: body.requestedAmount, note: body.note ?? null },
    signal,
  });
  return res.data as unknown as RetentionRelease;
}

export async function approveRetentionRelease(
  releaseId: string,
  body: { approvedAmount?: number | null; reason?: string | null },
  signal?: AbortSignal,
): Promise<RetentionRelease> {
  const res = await openapiRequest("/api/v1/retention-releases/{id}/approve", "post", {
    pathParams: { id: releaseId },
    body: { approvedAmount: body.approvedAmount ?? null, reason: body.reason ?? null },
    signal,
  });
  return res.data as unknown as RetentionRelease;
}

export async function rejectRetentionRelease(
  releaseId: string,
  reason: string,
  signal?: AbortSignal,
): Promise<RetentionRelease> {
  const res = await openapiRequest("/api/v1/retention-releases/{id}/reject", "post", {
    pathParams: { id: releaseId },
    body: { reason },
    signal,
  });
  return res.data as unknown as RetentionRelease;
}

export async function cancelRetentionRelease(
  releaseId: string,
  reason: string,
  signal?: AbortSignal,
): Promise<RetentionRelease> {
  const res = await openapiRequest("/api/v1/retention-releases/{id}/cancel", "post", {
    pathParams: { id: releaseId },
    body: { reason },
    signal,
  });
  return res.data as unknown as RetentionRelease;
}

export async function listContractVersions(id: string, signal?: AbortSignal): Promise<ContractVersion[]> {
  const res = await openapiRequest("/api/v1/contracts/{id}/versions", "get", {
    pathParams: { id },
    signal,
  });
  const data = (res.data as unknown) as ContractVersion[] | { items?: ContractVersion[] } | null;
  if (Array.isArray(data)) return data;
  if (data && Array.isArray((data as { items?: ContractVersion[] }).items)) {
    return (data as { items: ContractVersion[] }).items;
  }
  return [];
}
export interface GuaranteeDetail {
  id: string;
  guaranteeNumber: string;
  contractId: string;
  projectId: string;
  guaranteeType: string;
  bankPartyId: string;
  bankRef: string;
  amount?: number | null;
  currency: string;
  issueDate: string;
  expiryDate: string;
  status: string;
  reducesWithAdvance: boolean;
  currentAmount?: number | null;
  renewedFromId: string | null;
  releaseDate: string | null;
  fileId: string | null;
  createdAt: string;
  rowVersion: number;
}

export async function getGuarantee(id: string, signal?: AbortSignal): Promise<GuaranteeDetail> {
  const res = await openapiRequest("/api/v1/guarantees/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as GuaranteeDetail;
}

export async function listGuarantees(
  params?: { contractId?: string; projectId?: string; status?: string },
  signal?: AbortSignal,
): Promise<GuaranteeDetail[]> {
  const res = await openapiRequest("/api/v1/guarantees", "get", {
    query: params as never,
    signal,
  });
  const raw = res.data as unknown as GuaranteeDetail[] | { items?: GuaranteeDetail[] } | undefined;
  return Array.isArray(raw) ? raw : (raw?.items ?? []);
}

export async function createGuarantee(body: {
  contractId: string;
  guaranteeType: string;
  bankPartyId: string;
  bankRef: string;
  amount: number;
  issueDate: string;
  expiryDate: string;
  reducesWithAdvance?: boolean;
}): Promise<GuaranteeDetail> {
  const res = await openapiRequest("/api/v1/guarantees", "post", {
    body: {
      ...body,
      reducesWithAdvance: body.reducesWithAdvance ?? false,
    },
  });
  return res.data as unknown as GuaranteeDetail;
}

export async function createContract(body: {
  projectId: string;
  clientPartyId: string;
  title: string;
  contractType: string;
  currency: string;
  externalRef?: string | null;
  version: {
    contractValue?: number;
    startDate?: string;
    completionDate?: string;
  };
}): Promise<ContractDetail> {
  const res = await openapiRequest("/api/v1/contracts", "post", {
    body,
  });
  return res.data as unknown as ContractDetail;
}

export async function createBoqItem(
  contractId: string,
  body: {
    itemNo: string;
    kind: string;
    descriptionAr: string | null;
    descriptionEn: string | null;
    unitCode: string | null;
    originalQty: number;
    originalRate: number;
    parentId?: string | null;
    workPackageId?: string | null;
    costCodeId?: string | null;
    sortOrder?: number;
  },
): Promise<BoqItem> {
  const res = await openapiRequest("/api/v1/contracts/{contractId}/boq-items", "post", {
    pathParams: { contractId },
    body: {
      ...body,
      sortOrder: body.sortOrder ?? 0,
    },
  });
  return res.data as unknown as BoqItem;
}

export async function updateBoqItem(
  contractId: string,
  itemId: string,
  body: {
    descriptionAr: string | null;
    descriptionEn: string | null;
    unitCode: string | null;
    originalQty: number;
    originalRate: number;
    parentId?: string | null;
    workPackageId?: string | null;
    costCodeId?: string | null;
    sortOrder?: number;
  },
): Promise<BoqItem> {
  const res = await openapiRequest("/api/v1/contracts/{contractId}/boq-items/{itemId}", "patch", {
    pathParams: { contractId, itemId },
    body: {
      ...body,
      sortOrder: body.sortOrder ?? 0,
    },
  });
  return res.data as unknown as BoqItem;
}

export async function deleteBoqItem(contractId: string, itemId: string): Promise<void> {
  await openapiRequest("/api/v1/contracts/{contractId}/boq-items/{itemId}", "delete", {
    pathParams: { contractId, itemId },
  });
}

export interface BoqImportBatch {
  id?: string;
  batchId?: string;
  status?: string | null;
  totalRows?: number | null;
  validRows?: number | null;
  errorCount?: number | null;
  fileName?: string | null;
}

export interface BoqImportPreview {
  batchId?: string;
  status?: string | null;
  totalRows?: number | null;
  rowCount?: number | null;
  validRows?: number | null;
  errorCount?: number | null;
  errors?: { rowNumber?: number | null; message?: string | null }[] | null;
  issues?: { rowNumber?: number | null; message?: string | null }[] | null;
}

export async function uploadBoqImport(
  contractId: string,
  file: File,
): Promise<BoqImportBatch> {
  const formData = new FormData();
  formData.append("file", file);
  const res = await apiRequest<BoqImportBatch>(
    `/api/v1/contracts/${encodeURIComponent(contractId)}/boq-imports`,
    {
      method: "POST",
      body: formData,
    },
  );
  return (res.data as unknown as BoqImportBatch) ?? {};
}

export async function previewBoqImport(
  contractId: string,
  batchId: string,
): Promise<BoqImportPreview> {
  const res = await openapiRequest(
    "/api/v1/contracts/{contractId}/boq-imports/{batchId}/preview",
    "get",
    { pathParams: { contractId, batchId } },
  );
  return (res.data as unknown as BoqImportPreview) ?? {};
}

export async function commitBoqImport(
  contractId: string,
  batchId: string,
): Promise<void> {
  await openapiRequest(
    "/api/v1/contracts/{contractId}/boq-imports/{batchId}/commit",
    "post",
    { pathParams: { contractId, batchId } },
  );
}

export async function updateContractHeader(
  id: string,
  body: { title: string; externalRef?: string | null },
  ifMatch?: string,
): Promise<ContractDetail> {
  const res = await openapiRequest("/api/v1/contracts/{id}", "patch", {
    pathParams: { id },
    body,
    ifMatch,
  });
  return res.data as unknown as ContractDetail;
}

export async function startContractAmendment(
  id: string,
  body: { changeReason: string; fromVersionId?: string | null },
): Promise<ContractVersion> {
  const res = await openapiRequest("/api/v1/contracts/{id}/versions", "post", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as ContractVersion;
}

export interface UpdateContractVersionInput {
  contractValue: number;
  startDate: string;
  completionDate: string;
  defectsLiabilityMonths: number;
  paymentTermsDays: number;
  applicationCycleDay: number | null;
  advancePct: number;
  advanceRecoveryPct: number;
  retentionPct: number;
  retentionCapPct: number | null;
  vatTaxCodeId: string;
  vatRatePct: number;
  certificateRoundingScale: number;
  latePenaltyPctPerWeek: number | null;
  latePenaltyCapPct: number | null;
  voCumulativeAlertPct: number;
  termsJson?: string | null;
}

export async function updateContractVersion(
  id: string,
  versionId: string,
  body: UpdateContractVersionInput,
  ifMatch?: string,
): Promise<ContractVersion> {
  const res = await openapiRequest("/api/v1/contracts/{id}/versions/{versionId}", "put", {
    pathParams: { id, versionId },
    body,
    ifMatch,
  });
  return res.data as unknown as ContractVersion;
}

export async function signContractAmendment(
  id: string,
  versionId: string,
  body: { signedDate: string; boqMismatchAcknowledged?: boolean; boqMismatchReason?: string | null },
): Promise<ContractDetail> {
  const res = await openapiRequest("/api/v1/contracts/{id}/versions/{versionId}/sign", "post", {
    pathParams: { id, versionId },
    body: {
      signedDate: body.signedDate,
      boqMismatchAcknowledged: body.boqMismatchAcknowledged ?? false,
      boqMismatchReason: body.boqMismatchReason ?? null,
    },
  });
  return res.data as unknown as ContractDetail;
}

export async function updateGuarantee(
  id: string,
  body: {
    bankPartyId?: string | null;
    bankRef?: string | null;
    amount?: number | null;
    issueDate?: string | null;
    expiryDate?: string | null;
    reducesWithAdvance?: boolean | null;
    fileId?: string | null;
  },
  ifMatch?: string,
): Promise<GuaranteeDetail> {
  const res = await openapiRequest("/api/v1/guarantees/{id}", "patch", {
    pathParams: { id },
    body,
    ifMatch,
  });
  return res.data as unknown as GuaranteeDetail;
}

export async function renewGuarantee(
  id: string,
  body: {
    newExpiryDate: string;
    newAmount?: number | null;
    newBankRef?: string | null;
    fileId?: string | null;
    note?: string | null;
  },
  ifMatch?: string,
): Promise<GuaranteeDetail> {
  const res = await openapiRequest("/api/v1/guarantees/{id}/renew", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
  return res.data as unknown as GuaranteeDetail;
}

export async function releaseGuarantee(
  id: string,
  body: {
    releaseDate: string;
    fileId: string;
    reason?: string | null;
  },
  ifMatch?: string,
): Promise<GuaranteeDetail> {
  const res = await openapiRequest("/api/v1/guarantees/{id}/release", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
  return res.data as unknown as GuaranteeDetail;
}

export async function callGuarantee(
  id: string,
  body: {
    reason: string;
    fileId?: string | null;
  },
  ifMatch?: string,
): Promise<GuaranteeDetail> {
  const res = await openapiRequest("/api/v1/guarantees/{id}/call", "post", {
    pathParams: { id },
    body,
    ifMatch,
  });
  return res.data as unknown as GuaranteeDetail;
}
