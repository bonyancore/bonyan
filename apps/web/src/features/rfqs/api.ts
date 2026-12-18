import { openapiRequest, type RequestBodyFor } from "@/lib/api/openapi";

/**
 * Procurement — Requests for Quotation (RFQs).
 *
 * The RFQ endpoints publish request-body schemas but no response schemas in
 * OpenAPI. The response types below are transcribed from
 * `Procurement.Contracts/Dtos/RequestsForQuotation.cs` and
 * `Procurement.Core/Domain/RequestsForQuotation/QuoteComparisonCalculator.cs`.
 * Request bodies stay typed off the generated contract.
 */

export interface RfqLine {
  id: string;
  purchaseRequestLineId: string;
  workPackageId: string;
  costCodeId: string;
  materialId: string | null;
  description: string;
  quantity: number;
  unitCode: string;
}

export interface RfqInvitation {
  supplierId: string;
  channel: string;
  status: string;
  viewedAt: string | null;
  respondedAt: string | null;
}

export interface RfqQuoteLine {
  id: string;
  rfqLineId: string;
  quantity: number;
  unitPrice: number;
  discountPct: number;
  vatRatePct: number;
  specMatch: string;
  leadTimeDays: number;
}

export interface RfqQuote {
  id: string;
  supplierId: string;
  quoteNumber: string;
  supplierQuoteReference: string | null;
  revisionNo: number;
  supersedesId: string | null;
  isCurrent: boolean;
  status: string;
  channel: string;
  currency: string;
  fxRate: number;
  receivedOn: string;
  validUntil: string | null;
  creditDays: number;
  advancePct: number;
  isLate: boolean;
  lines: RfqQuoteLine[];
}

export interface RfqComparisonRow {
  quoteId: string;
  rowNo: number;
  landedAmount: number;
  creditValueAmount: number;
  advanceCostAmount: number;
  effectiveAmount: number;
  leadTimeDays: number;
  reliabilityScore: number;
  costScore: number | null;
  leadTimeScore: number | null;
  totalScore: number | null;
  rank: number | null;
  exclusionReason: string | null;
  priceAboveRecent: boolean;
}

export interface RfqActivity {
  id: string;
  action: string;
  at: string;
  actorId: string | null;
  note: string | null;
}

export interface RfqDetails {
  id: string;
  rfqNumber: string;
  projectId: string;
  title: string;
  status: string;
  deadlineAt: string;
  needByDate: string | null;
  instructions: string | null;
  sentAt: string | null;
  closedAt: string | null;
  awardedAt: string | null;
  awardedBy: string | null;
  awardReason: string | null;
  awardOverrideReason: string | null;
  rowVersion: number;
  lines: RfqLine[];
  invitations: RfqInvitation[];
  quotes: RfqQuote[];
  comparison: RfqComparisonRow[];
  purchaseOrderId: string | null;
  sourcePurchaseRequestId?: string | null;
  activity?: RfqActivity[];
}

export interface RfqListPage {
  items: RfqDetails[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface QuoteComparisonWeights {
  cost: number;
  leadTime: number;
  reliability: number;
}

export interface QuoteComparisonLine {
  quoteId: string;
  landedAmount: number;
  creditValueAmount: number;
  advanceCostAmount: number;
  effectiveAmount: number;
  leadTimeDays: number;
  reliabilityScore: number;
  costScore: number | null;
  leadTimeScore: number | null;
  totalScore: number | null;
  rank: number | null;
  exclusionReason: string | null;
  priceAboveRecent: boolean;
}

export interface QuoteComparisonResult {
  rfqId: string;
  formulaVersion: string;
  weights: QuoteComparisonWeights;
  financingRateMonthlyPct: number;
  lines: QuoteComparisonLine[];
}

export type CreateRfqBody = RequestBodyFor<"/api/v1/procurement/rfqs", "post">;
export type AddRfqInvitationBody = RequestBodyFor<
  "/api/v1/procurement/rfqs/{id}/invitations",
  "post"
>;
export type CaptureRfqQuoteBody = RequestBodyFor<
  "/api/v1/procurement/rfqs/{id}/suppliers/{supplierId}/quotes",
  "post"
>;
export type ExtendRfqDeadlineBody = RequestBodyFor<
  "/api/v1/procurement/rfqs/{id}/extend-deadline",
  "post"
>;
export type ReopenRfqBody = RequestBodyFor<"/api/v1/procurement/rfqs/{id}/reopen", "post">;
export type AwardRfqBody = RequestBodyFor<"/api/v1/procurement/rfqs/{id}/award", "post">;
export type CancelRfqBody = RequestBodyFor<"/api/v1/procurement/rfqs/{id}/cancel", "post">;

const EMPTY_PAGE: RfqListPage = { items: [], page: 1, pageSize: 50, totalCount: 0 };

export async function listRfqs(
  projectId: string,
  params?: { status?: string; page?: number; pageSize?: number },
  signal?: AbortSignal,
): Promise<RfqListPage> {
  const res = await openapiRequest("/api/v1/procurement/rfqs", "get", {
    query: {
      projectId,
      status: params?.status || undefined,
      page: params?.page,
      pageSize: params?.pageSize,
    } as never,
    signal,
  });
  return (res.data as unknown as RfqListPage) ?? EMPTY_PAGE;
}

export async function getRfq(id: string, signal?: AbortSignal): Promise<RfqDetails> {
  const res = await openapiRequest("/api/v1/procurement/rfqs/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as RfqDetails;
}

export async function createRfq(body: CreateRfqBody): Promise<RfqDetails> {
  const res = await openapiRequest("/api/v1/procurement/rfqs", "post", { body });
  return res.data as unknown as RfqDetails;
}

export async function addRfqInvitation(
  id: string,
  body: AddRfqInvitationBody,
): Promise<RfqDetails> {
  const res = await openapiRequest("/api/v1/procurement/rfqs/{id}/invitations", "post", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as RfqDetails;
}

export async function sendRfq(id: string): Promise<RfqDetails> {
  const res = await openapiRequest("/api/v1/procurement/rfqs/{id}/send", "post", {
    pathParams: { id },
  });
  return res.data as unknown as RfqDetails;
}

export async function captureRfqQuote(
  id: string,
  supplierId: string,
  body: CaptureRfqQuoteBody,
): Promise<RfqDetails> {
  const res = await openapiRequest(
    "/api/v1/procurement/rfqs/{id}/suppliers/{supplierId}/quotes",
    "post",
    { pathParams: { id, supplierId }, body },
  );
  return res.data as unknown as RfqDetails;
}

export async function reviseRfqQuote(
  id: string,
  quoteId: string,
  body: CaptureRfqQuoteBody,
): Promise<RfqDetails> {
  const res = await openapiRequest(
    "/api/v1/procurement/rfqs/{id}/quotes/{quoteId}/revisions",
    "post",
    { pathParams: { id, quoteId }, body },
  );
  return res.data as unknown as RfqDetails;
}

export async function extendRfqDeadline(
  id: string,
  body: ExtendRfqDeadlineBody,
): Promise<RfqDetails> {
  const res = await openapiRequest("/api/v1/procurement/rfqs/{id}/extend-deadline", "post", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as RfqDetails;
}

export async function closeRfq(id: string): Promise<RfqDetails> {
  const res = await openapiRequest("/api/v1/procurement/rfqs/{id}/close", "post", {
    pathParams: { id },
  });
  return res.data as unknown as RfqDetails;
}

export async function reopenRfq(id: string, body: ReopenRfqBody): Promise<RfqDetails> {
  const res = await openapiRequest("/api/v1/procurement/rfqs/{id}/reopen", "post", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as RfqDetails;
}

export async function compareRfq(
  id: string,
  signal?: AbortSignal,
): Promise<QuoteComparisonResult> {
  const res = await openapiRequest("/api/v1/procurement/rfqs/{id}/comparison", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as QuoteComparisonResult;
}

export async function freezeRfqComparison(id: string): Promise<RfqDetails> {
  const res = await openapiRequest("/api/v1/procurement/rfqs/{id}/comparison/freeze", "post", {
    pathParams: { id },
  });
  return res.data as unknown as RfqDetails;
}

export async function awardRfq(id: string, body: AwardRfqBody): Promise<RfqDetails> {
  const res = await openapiRequest("/api/v1/procurement/rfqs/{id}/award", "post", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as RfqDetails;
}

export async function cancelRfq(id: string, body: CancelRfqBody): Promise<RfqDetails> {
  const res = await openapiRequest("/api/v1/procurement/rfqs/{id}/cancel", "post", {
    pathParams: { id },
    body,
  });
  return res.data as unknown as RfqDetails;
}
