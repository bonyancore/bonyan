import { apiRequest } from '@/core/api/client';

export interface PurchaseOrderDeliverySlotDetails {
  plannedDate: string;
  plannedQuantity: number;
}

export interface PurchaseOrderLineDetails {
  id: string;
  lineNo: number;
  purchaseRequestLineId: string | null;
  quoteLineId: string | null;
  materialId: string | null;
  description: string;
  quantity: number;
  unitCode: string;
  unitPrice: number;
  discountPct: number;
  vatRatePct: number;
  lineAmount: number;
  lineVatAmount: number;
  workPackageId: string;
  costCodeId: string;
  neededByDate: string;
  receiptRequired: boolean;
  leadTimeDays: number;
  schedule: PurchaseOrderDeliverySlotDetails[];
}

export interface PurchaseOrderVersionDetails {
  id: string;
  versionNo: number;
  status: string;
  orderDate: string;
  currency: string;
  paymentTermsCode: string | null;
  creditDays: number;
  fxRate: number;
  headerDiscountAmount: number;
  transportAmount: number;
  transportVatRatePct: number;
  subtotalAmount: number;
  vatAmount: number;
  totalAmount: number;
  baseTotalAmount: number;
  otherChargesAmount: number;
  budgetDecision: string;
  changeReason: string | null;
  approvedBy: string | null;
  approvedAt: string | null;
  lines: PurchaseOrderLineDetails[];
}

export interface PurchaseOrderDetails {
  id: string;
  poNumber: string;
  projectId: string;
  supplierId: string;
  origin: string;
  status: string;
  currentVersionNo: number;
  pendingVersionNo: number | null;
  approvalInstanceId: string | null;
  issuedAt: string | null;
  issuedBy: string | null;
  cancelReason: string | null;
  rowVersion: number;
  versions: PurchaseOrderVersionDetails[];
}

export interface PurchaseOrderListPage {
  items: PurchaseOrderDetails[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export function getActivePoVersion(
  po: PurchaseOrderDetails | null | undefined,
): PurchaseOrderVersionDetails | null {
  if (!po || !Array.isArray(po.versions) || po.versions.length === 0) {
    return null;
  }
  return (
    po.versions.find((v) => v.versionNo === po.currentVersionNo) ??
    po.versions[po.versions.length - 1] ??
    null
  );
}

export async function listPurchaseOrders(
  projectId: string,
  status?: string,
  signal?: AbortSignal,
): Promise<PurchaseOrderListPage> {
  const res = await apiRequest<PurchaseOrderListPage>('/api/v1/procurement/purchase-orders', {
    method: 'GET',
    query: { projectId, status, page: 1, pageSize: 50 },
    signal,
  });
  return res.data;
}

export async function getPurchaseOrder(
  id: string,
  signal?: AbortSignal,
): Promise<PurchaseOrderDetails> {
  const res = await apiRequest<PurchaseOrderDetails>(
    `/api/v1/procurement/purchase-orders/${encodeURIComponent(id)}`,
    { method: 'GET', signal },
  );
  return res.data;
}
