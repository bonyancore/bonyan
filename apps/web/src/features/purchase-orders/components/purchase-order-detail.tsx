"use client";

import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Link, useRouter } from "@/i18n/navigation";
import { AlertTriangle, ArrowLeft } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Textarea } from "@/components/ui/field";
import { KpiRow } from "@/components/ui/kpi-row";
import { RecordStatus } from "@/components/ui/record-status";
import { StatTile } from "@/components/ui/stat-tile";
import { WorkflowStepper, type WorkflowStep } from "@/components/ui/workflow-stepper";
import { PageHeader } from "@/components/shell/page-header";
import { StatusChip } from "@/components/ui/status-chip";
import { Chip } from "@/components/ui/chip";
import { PERMISSIONS } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useUserDirectory } from "@/features/users/use-user-directory";
import { useProjectDetails } from "@/features/projects/queries";
import { useSuppliers } from "../queries";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { ApiError } from "@/lib/api/client";
import { downloadPurchaseOrderPdf, type PurchaseOrder } from "../api";
import { listGoodsReceipts, getGoodsReceipt } from "@/features/goods-receipts/api";
import { listSupplierInvoices } from "@/features/supplier-invoices/api";
import { listPaymentBatches } from "@/features/payment-batches/api";

import { canAmend, canCancel, canIssue, canReplaceAmendment, canSubmit, currentVersion, etagFor, pendingVersion } from "../model";
import { useAcknowledgePurchaseOrder, usePurchaseOrder, useShortClosePurchaseOrder, useSubmitPurchaseOrder, useIssuePurchaseOrder, useCancelPurchaseOrder, useCreatePurchaseOrderAmendment } from "../queries";
import { ApprovalBar } from "@/features/approvals/approval-bar";
import { PurchaseOrderAmendmentPanel } from "./purchase-order-amendment-panel";
import { PurchaseOrderDraftPanel } from "./purchase-order-draft-panel";
import {
  budgetDecisionLabelKey,
  budgetDecisionTone,
  poOriginLabelKey,
  poStatusLabelKey,
  poStatusTone,
} from "../status";
import { ProcurementNav } from "./procurement-nav";
import { ProcurementJourney } from "@/features/procurement-journey/procurement-journey";
import { RecordHistoryLink } from "@/features/audit/record-history-link";
import { stateForPurchaseOrderStatus } from "@/lib/status-maps";

export function PurchaseOrderDetail({ orderId }: { orderId: string }) {
  const t = useTranslations("purchaseOrders");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { can, user } = useAuth();
  const { resolveUserName } = useUserDirectory();
  const router = useRouter();
  const numerals = user?.numerals ?? null;

  const query = usePurchaseOrder(orderId);
  const order = query.data?.data as PurchaseOrder | undefined;
  const projectQuery = useProjectDetails(order?.projectId);
  const suppliersQuery = useSuppliers();
  const supplierList = Array.isArray(suppliersQuery.data?.data) ? suppliersQuery.data.data : [];
  const supplier = supplierList.find((s) => s.partyId === order?.supplierId);
  const supplierName = supplier?.nameEn ?? supplier?.nameAr ?? null;

  const [cancelOpen, setCancelOpen] = useState(false);
  const [cancelReason, setCancelReason] = useState("");
  const [submitOpen, setSubmitOpen] = useState(false);
  const [issueOpen, setIssueOpen] = useState(false);
  const [amendOpen, setAmendOpen] = useState(false);
  const [amendReason, setAmendReason] = useState("");
  const [shortCloseOpen, setShortCloseOpen] = useState(false);
  const [shortCloseReason, setShortCloseReason] = useState("");
  const [pdfLoading, setPdfLoading] = useState(false);
  const [actionError, setActionError] = useState<unknown>(null);

  const projectId = order?.projectId ?? "";
  const submitMutation = useSubmitPurchaseOrder(projectId);
  const issueMutation = useIssuePurchaseOrder(projectId);
  const acknowledgeMutation = useAcknowledgePurchaseOrder(projectId);
  const shortCloseMutation = useShortClosePurchaseOrder(projectId);
  const cancelMutation = useCancelPurchaseOrder(projectId);
  const amendMutation = useCreatePurchaseOrderAmendment(projectId);

  const canSubmitPermission = can(PERMISSIONS.PROCUREMENT_PO_CREATE);
  const canIssuePermission = can(PERMISSIONS.PROCUREMENT_PO_ISSUE);
  const canAmendPermission = can(PERMISSIONS.PROCUREMENT_PO_AMEND);
  const canCancelPermission = can(PERMISSIONS.PROCUREMENT_PO_CANCEL);

  const ver = order ? currentVersion(order) : undefined;
  const pend = order ? pendingVersion(order) : undefined;

  const goodsReceiptsQuery = useQuery({
    queryKey: ["purchase-orders", "goods-receipts", projectId, orderId],
    queryFn: ({ signal }) => listGoodsReceipts({ projectId, purchaseOrderId: orderId, pageSize: 100 }, signal),
    enabled: Boolean(projectId && orderId),
  });

  const grRows = useMemo(() => goodsReceiptsQuery.data?.items ?? [], [goodsReceiptsQuery.data]);
  const grDetailQuery = useQuery({
    queryKey: ["purchase-orders", "goods-receipt-details", orderId, grRows.map((g) => g.id).join(",")],
    queryFn: ({ signal }) => Promise.all(grRows.map((g) => getGoodsReceipt(g.id, signal))),
    enabled: Boolean(projectId && orderId && grRows.length > 0),
  });
  const grDetailRows = useMemo(() => grDetailQuery.data ?? [], [grDetailQuery.data]);

  const receivedByLine = useMemo(() => {
    const map = new Map<string, { delivered: number; accepted: number; rejected: number }>();
    for (const d of grDetailRows) {
      for (const line of d.lines ?? []) {
        const key = line.purchaseOrderLineId;
        const prev = map.get(key) ?? { delivered: 0, accepted: 0, rejected: 0 };
        map.set(key, {
          delivered: prev.delivered + (line.deliveredQty ?? 0),
          accepted: prev.accepted + (line.acceptedQty ?? 0),
          rejected: prev.rejected + (line.rejectedQty ?? 0),
        });
      }
    }
    return map;
  }, [grDetailRows]);
  const supplierInvoicesQuery = useQuery({
    queryKey: ["purchase-orders", "supplier-invoices", projectId, orderId],
    queryFn: ({ signal }) => listSupplierInvoices({ projectId, purchaseOrderId: orderId, pageSize: 100 }, signal),
    enabled: Boolean(projectId && orderId),
  });
  const paymentBatchesQuery = useQuery({
    queryKey: ["purchase-orders", "payment-batches", projectId, orderId],
    queryFn: async ({ signal }) => {
      const page = await listPaymentBatches({ projectId, purchaseOrderId: orderId, pageSize: 100 }, signal);
      return page.items;
    },
    enabled: Boolean(projectId && orderId),
  });

  const handle = async (fn: () => Promise<unknown>) => {
    setActionError(null);
    try {
      await fn();
    } catch (err) {
      setActionError(err);
    }
  };

  if (query.isLoading) {
    return (
      <>
        <ProcurementNav />
        <div className="space-y-2" role="status">
          <Card className="h-20 animate-pulse" />
          <Card className="h-40 animate-pulse" />
        </div>
      </>
    );
  }

  if (query.isError || !order) {
    return (
      <>
        <ProcurementNav />
        <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
          <span role="alert" className="text-ui text-danger-900">
            {tErrors(resolveErrorKey(query.error))}
          </span>
          <Button variant="outline" size="sm" onClick={() => query.refetch()}>
            {t("retry")}
          </Button>
        </Card>
      </>
    );
  }

  const actionErrorText =
    actionError instanceof ApiError
      ? tErrors(resolveErrorKey(actionError))
      : actionError
        ? tErrors("http.unknown")
        : null;

  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={`${t("detailTitle")} · ${order.poNumber}`}
        subtitle={t("detailSubtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("title"), href: "/procurement/purchase-orders" },
          { label: order.poNumber },
        ]}
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <RecordHistoryLink entityType="procurement.purchase_order" entityId={orderId} />
            <Button variant="ghost" size="sm" onClick={() => router.push(`/procurement/purchase-orders/${orderId}/reconciliation`)}>
              {t("reconciliationTitle")}
            </Button>
            <Button variant="ghost" onClick={() => router.push("/procurement/purchase-orders")}>
              <ArrowLeft className="h-4 w-4 rtl:rotate-180" />
              {t("backToList")}
            </Button>
          </div>
        }
      />

      <ProcurementJourney
        stages={[
          {
            key: "purchase-request",
            label: "Purchase request",
            href: order.sourcePurchaseRequestId ? `/procurement/purchase-requests/${order.sourcePurchaseRequestId}` : null,
            recordLabel: order.sourcePurchaseRequestId?.slice(0, 8) ?? null,
            status: order.sourcePurchaseRequestId ? "completed" : "not_created",
          },
          {
            key: "rfq",
            label: "RFQ",
            href: order.sourceRfqId ? `/procurement/rfqs/${order.sourceRfqId}` : null,
            recordLabel: order.sourceRfqId?.slice(0, 8) ?? null,
            status: order.sourceRfqId ? "completed" : "not_created",
          },
          {
            key: "purchase-order",
            label: "Purchase order",
            href: `/procurement/purchase-orders/${orderId}`,
            recordLabel: order.poNumber ?? orderId.slice(0, 8),
            status:
              order.status === "issued" || order.status === "closed"
                ? "completed"
                : order.status === "cancelled"
                  ? "blocked"
                  : "in_progress",
          },
          {
            key: "goods-receipt",
            label: "Goods receipt",
            href: goodsReceiptsQuery.data?.items?.[0] ? `/procurement/goods-receipts/${goodsReceiptsQuery.data.items[0].id}` : null,
            recordLabel: goodsReceiptsQuery.data?.items?.length
              ? `${goodsReceiptsQuery.data.items.length} GRs`
              : null,
            status: (goodsReceiptsQuery.data?.items?.length ?? 0) > 0
              ? order.status === "closed"
                ? "completed"
                : "in_progress"
              : "not_created",
          },
          {
            key: "supplier-invoice",
            label: "Supplier invoice",
            href: supplierInvoicesQuery.data?.items?.[0] ? `/procurement/supplier-invoices/${supplierInvoicesQuery.data.items[0].id}` : null,
            recordLabel: supplierInvoicesQuery.data?.items?.length
              ? `${supplierInvoicesQuery.data.items.length} invoices`
              : null,
            status: (supplierInvoicesQuery.data?.items?.length ?? 0) > 0 ? "in_progress" : "not_created",
          },
          {
            key: "payment",
            label: "Payment",
            href: paymentBatchesQuery.data?.[0] ? `/procurement/payment-batches/${paymentBatchesQuery.data[0].id}` : null,
            recordLabel: paymentBatchesQuery.data?.length
              ? `${paymentBatchesQuery.data.length} batches`
              : null,
            status: (paymentBatchesQuery.data?.length ?? 0) > 0 ? "in_progress" : "not_created",
          },
        ]}
      />

      {actionErrorText ? (
        <Card className="flex items-start gap-2 border-s-4 border-danger-700 p-4 text-ui text-danger-900">
          <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
          <span role="alert">{actionErrorText}</span>
        </Card>
      ) : null}

      {order.approvalInstanceId ? (
        <ApprovalBar instanceId={order.approvalInstanceId} onDecided={() => void query.refetch()} />
      ) : null}

      {order.status === "draft" && ver && canSubmitPermission ? (
        <PurchaseOrderDraftPanel
          order={order}
          version={ver}
          onError={(err) => setActionError(err)}
          onSaved={() => {
            setActionError(null);
            void query.refetch();
          }}
        />
      ) : null}

      {pend ? (
        <PurchaseOrderAmendmentPanel
          order={order}
          current={ver}
          pending={pend}
          canEdit={canAmendPermission && canReplaceAmendment(order)}
          numerals={numerals}
          onError={(err) => setActionError(err)}
          onSaved={() => setActionError(null)}
        />
      ) : null}

      <Card className="space-y-3 p-5">
        <div className="grid gap-3 sm:grid-cols-2">
          <div>
            <Overline>{t("poNumber")}</Overline>
            <p className="text-ui font-medium text-foreground">{order.poNumber}</p>
          </div>
          <div>
            <Overline>{t("status")}</Overline>
            <StatusChip
              tone={poStatusTone(order.status)}
              state={stateForPurchaseOrderStatus(order.status)}
            >
              {t(poStatusLabelKey(order.status))}
            </StatusChip>
          </div>
          {order.approvalInstanceId ? (
            <div>
              <Overline>{t("viewApproval")}</Overline>
              <Button variant="ghost" size="sm" onClick={() => router.push(`/system/approvals/instances/${order.approvalInstanceId}`)}>
                {t("viewApproval")}
              </Button>
            </div>
          ) : null}
          <div>
            <Overline>{t("supplier")}</Overline>
            <p className="text-ui text-foreground">{supplierName ?? order.supplierId.slice(0, 8)}</p>
          </div>
          {projectQuery.data?.data ? (
            <div>
              <Overline>{t("project")}</Overline>
              <p className="text-ui text-foreground">
                {projectQuery.data.data.nameEn ?? projectQuery.data.data.nameAr}
              </p>
            </div>
          ) : null}
          {order.issuedBy ? (
            <div>
              <Overline>{t("issuedBy")}</Overline>
              <p className="text-ui text-foreground">{resolveUserName(order.issuedBy)}</p>
            </div>
          ) : null}
          {order.sourceQuoteId ? (
            <div>
              <Overline>{t("sourceQuote")}</Overline>
              <p className="text-ui text-foreground">{order.sourceQuoteId.slice(0, 8)}</p>
              {order.sourceRfqId ? (
                <Link href={`/procurement/rfqs/${order.sourceRfqId}`} className="text-ui font-medium text-primary hover:underline">
                  {t("viewRfq")}
                </Link>
              ) : null}
            </div>
          ) : null}
          {order.sourcePurchaseRequestId ? (
            <div>
              <Overline>{t("sourcePurchaseRequest")}</Overline>
              <Link
                href={`/procurement/purchase-requests/${order.sourcePurchaseRequestId}`}
                className="text-ui font-medium text-primary hover:underline"
              >
                {t("viewPurchaseRequest")}
              </Link>
            </div>
          ) : null}
          {order.sourceRfqId ? (
            <div>
              <Overline>{t("sourceRfq")}</Overline>
              <Link
                href={`/procurement/rfqs/${order.sourceRfqId}`}
                className="text-ui font-medium text-primary hover:underline"
              >
                {t("viewRfq")}
              </Link>
            </div>
          ) : null}
          <div>
            <Overline>{t("origin")}</Overline>
            <p className="text-ui text-foreground">{t(poOriginLabelKey(order.origin))}</p>
          </div>
          <div>
            <Overline>{t("version")}</Overline>
            <p className="num text-ui text-foreground">
              v{order.currentVersionNo}
              {order.pendingVersionNo ? ` → v${order.pendingVersionNo}` : ""}
            </p>
          </div>
          {order.issuedAt ? (
            <div>
              <Overline>{t("issuedAt")}</Overline>
              <p className="text-ui text-foreground">{formatDateValue(order.issuedAt, { locale, numerals })}</p>
            </div>
          ) : null}
          {order.cancelReason ? (
            <div>
              <Overline>{t("cancelReason")}</Overline>
              <p className="text-ui text-foreground">{order.cancelReason}</p>
            </div>
          ) : null}
        </div>

        <div className="flex flex-wrap gap-2 pt-2">
          {canSubmitPermission && canSubmit(order) ? (
            <Button
              size="sm"
              disabled={submitMutation.isPending}
              onClick={() => setSubmitOpen(true)}
            >
              {submitMutation.isPending ? t("submitting") : t("submit")}
            </Button>
          ) : null}
          {canIssuePermission && canIssue(order) ? (
            <Button
              size="sm"
              disabled={issueMutation.isPending}
              onClick={() => setIssueOpen(true)}
            >
              {issueMutation.isPending ? t("issuing") : t("issue")}
            </Button>
          ) : null}
          {canIssuePermission && order.status.toLowerCase() === "issued" ? (
            <Button
              variant="outline"
              size="sm"
              disabled={acknowledgeMutation.isPending}
              onClick={() =>
                handle(async () => {
                  await acknowledgeMutation.mutateAsync(order.id);
                })
              }
            >
              {acknowledgeMutation.isPending ? t("acknowledging") : t("acknowledge")}
            </Button>
          ) : null}
          {canAmendPermission &&
          ["issued", "acknowledged", "partlyreceived", "partly_received"].includes(
            order.status.toLowerCase(),
          ) ? (
            <Button variant="outline" size="sm" onClick={() => setShortCloseOpen(true)}>
              {t("shortClose")}
            </Button>
          ) : null}
          <Button
            variant="ghost"
            size="sm"
            disabled={pdfLoading}
            onClick={() =>
              handle(async () => {
                setPdfLoading(true);
                try {
                  const { blob, fileName } = await downloadPurchaseOrderPdf(
                    order.id,
                    locale === "en" ? "en" : "ar",
                  );
                  const url = URL.createObjectURL(blob);
                  const anchor = document.createElement("a");
                  anchor.href = url;
                  anchor.download = fileName ?? `${order.poNumber}.pdf`;
                  document.body.appendChild(anchor);
                  anchor.click();
                  anchor.remove();
                  URL.revokeObjectURL(url);
                } finally {
                  setPdfLoading(false);
                }
              })
            }
          >
            {pdfLoading ? t("downloadingPdf") : t("downloadPdf")}
          </Button>
          {canAmendPermission && canAmend(order) ? (
            <Button variant="outline" size="sm" onClick={() => setAmendOpen(true)}>
              {t("amendOrder")}
            </Button>
          ) : null}
          {canCancelPermission && canCancel(order) ? (
            <Button variant="outline" size="sm" onClick={() => setCancelOpen(true)}>
              {t("cancelOrder")}
            </Button>
          ) : null}
        </div>
      </Card>

      {(goodsReceiptsQuery.data?.items?.length ?? 0) > 0 ? (
        <Card className="space-y-2 p-5">
          <h2 className="text-h2 text-foreground">{t("relatedGoodsReceipts")}</h2>
          <div className="space-y-2">
            {goodsReceiptsQuery.data!.items.map((gr) => (
              <div key={gr.id} className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-border px-3 py-2">
                <div className="flex items-center gap-2">
                  <span className="text-ui font-medium text-foreground">{gr.grnNumber ?? gr.id.slice(0, 8)}</span>
                  <StatusChip tone="neutral">{gr.status}</StatusChip>
                </div>
                <Link href={`/procurement/goods-receipts/${gr.id}`} className="text-ui font-medium text-primary hover:underline">
                  {t("viewGoodsReceipt")}
                </Link>
              </div>
            ))}
          </div>
        </Card>
      ) : null}

      {(supplierInvoicesQuery.data?.items?.length ?? 0) > 0 ? (
        <Card className="space-y-2 p-5">
          <h2 className="text-h2 text-foreground">{t("relatedSupplierInvoices")}</h2>
          <div className="space-y-2">
            {supplierInvoicesQuery.data!.items.map((inv) => (
              <div key={inv.id} className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-border px-3 py-2">
                <div className="flex items-center gap-2">
                  <span className="text-ui font-medium text-foreground">{inv.supplierInvoiceNumber}</span>
                  <RecordStatus domain="supplierInvoice" value={inv.status} />
                </div>
                <Link href={`/procurement/supplier-invoices/${inv.id}`} className="text-ui font-medium text-primary hover:underline">
                  {t("viewSupplierInvoice")}
                </Link>
              </div>
            ))}
          </div>
        </Card>
      ) : null}

      {ver ? (
        <KpiRow>
          <StatTile
            label={t("total")}
            value={formatCurrency(ver.totalAmount, ver.currency, { locale, numerals })}
          />
          <StatTile
            label={t("subtotal")}
            value={formatCurrency(ver.subtotalAmount, ver.currency, { locale, numerals })}
          />
          <StatTile
            label={t("vat")}
            value={formatCurrency(ver.vatAmount, ver.currency, { locale, numerals })}
          />
          <StatTile
            label={t("budget")}
            value={<Chip tone={budgetDecisionTone(ver.budgetDecision)}>{t(budgetDecisionLabelKey(ver.budgetDecision))}</Chip>}
          />
        </KpiRow>
      ) : null}

      <Card className="space-y-3 p-4">
        <Overline>{t("shipmentStepperTitle")}</Overline>
        <WorkflowStepper
          orientation="vertical"
          steps={([
            {
              id: "pr",
              label: t("stepPurchaseRequest"),
              state: order.sourcePurchaseRequestId ? "completed" : "not-applicable",
              hint: order.sourcePurchaseRequestId ? order.sourcePurchaseRequestId.slice(0, 8) : undefined,
            },
            {
              id: "rfq",
              label: t("stepRfq"),
              state: order.sourceRfqId ? "completed" : "not-applicable",
              hint: order.sourceRfqId ? order.sourceRfqId.slice(0, 8) : undefined,
            },
            {
              id: "po",
              label: t("stepPurchaseOrder"),
              state:
                order.status === "issued" || order.status === "closed"
                  ? "completed"
                  : order.status === "cancelled"
                    ? "blocked"
                    : "current",
              hint: order.poNumber,
            },
            {
              id: "gr",
              label: t("stepGoodsReceipt"),
              state:
                (goodsReceiptsQuery.data?.items?.length ?? 0) > 0
                  ? order.status === "closed"
                    ? "completed"
                    : "current"
                  : "upcoming",
              hint: goodsReceiptsQuery.data?.items?.length
                ? String(goodsReceiptsQuery.data.items.length)
                : undefined,
            },
            {
              id: "inv",
              label: t("stepSupplierInvoice"),
              state: (supplierInvoicesQuery.data?.items?.length ?? 0) > 0 ? "completed" : "upcoming",
              hint: supplierInvoicesQuery.data?.items?.length
                ? String(supplierInvoicesQuery.data.items.length)
                : undefined,
            },
            {
              id: "pay",
              label: t("stepPayment"),
              state: (paymentBatchesQuery.data?.length ?? 0) > 0 ? "completed" : "upcoming",
              hint: paymentBatchesQuery.data?.length
                ? String(paymentBatchesQuery.data.length)
                : undefined,
            },
          ] as WorkflowStep[])}
        />
      </Card>

      {pend ? (
        <PurchaseOrderAmendmentPanel
          order={order}
          current={ver}
          pending={pend}
          canEdit={canAmendPermission && canReplaceAmendment(order)}
          numerals={numerals}
          onError={(err) => setActionError(err)}
          onSaved={() => setActionError(null)}
        />
      ) : null}

      {(paymentBatchesQuery.data?.length ?? 0) > 0 ? (
        <Card className="space-y-2 p-5">
          <h2 className="text-h2 text-foreground">{t("relatedPaymentBatches")}</h2>
          <div className="space-y-2">
            {paymentBatchesQuery.data!.map((batch) => (
              <div key={batch.id} className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-border px-3 py-2">
                <div className="flex items-center gap-2">
                  <span className="text-ui font-medium text-foreground">{batch.batchNumber}</span>
                  <RecordStatus domain="paymentBatch" value={batch.status} />
                </div>
                <Link href={`/procurement/payment-batches/${batch.id}`} className="text-ui font-medium text-primary hover:underline">
                  {t("viewPaymentBatch")}
                </Link>
              </div>
            ))}
          </div>
        </Card>
      ) : null}

      {ver ? (
        <Card className="space-y-3 p-5">
          <div className="flex items-center justify-between gap-2">
            <h2 className="text-h2 text-foreground">{t("version")} {ver.versionNo}</h2>
          </div>
          <div className="grid gap-2 text-caption text-muted-foreground sm:grid-cols-3">
            <span>{t("orderDate")}: {formatDateValue(ver.orderDate, { locale, numerals })}</span>
            <span>{t("currency")}: {ver.currency}</span>
            <span>{t("transport")}: {formatCurrency(ver.transportAmount, ver.currency, { locale, numerals })}</span>
            <span>{t("paymentTerms")}: {ver.paymentTermsCode ?? "—"} ({ver.creditDays}d)</span>
          </div>

          <div className="hidden overflow-x-auto sm:block">
            <table className="w-full min-w-[720px] border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th className="px-3 py-2 text-start font-medium">{t("lineNo")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("description")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("quantity")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("unitPrice")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("lineAmount")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("received")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("remaining")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("neededBy")}</th>
                </tr>
              </thead>
              <tbody>
                {ver.lines.map((line) => (
                  <tr key={line.id} className="border-b border-border last:border-0">
                    <td className="px-3 py-2"><span className="num">{line.lineNo}</span></td>
                    <td className="px-3 py-2">{line.description}</td>
                    <td className="px-3 py-2"><span className="num">{line.quantity} {line.unitCode}</span></td>
                    <td className="px-3 py-2"><span className="num">{formatCurrency(line.unitPrice, ver.currency, { locale, numerals })}</span></td>
                    <td className="px-3 py-2"><span className="num">{formatCurrency(line.lineAmount, ver.currency, { locale, numerals })}</span></td>
                    <td className="px-3 py-2"><span className="num">{(() => {
                        const r = receivedByLine.get(line.id);
                        if (!r) return "—";
                        return `${r.accepted}/${r.rejected}`;
                      })()}</span></td>
                    <td className="px-3 py-2"><span className="num">{(() => {
                        const r = receivedByLine.get(line.id);
                        const remaining = Math.max(0, line.quantity - (r?.accepted ?? 0));
                        return remaining;
                      })()}</span></td>
                    <td className="px-3 py-2">{formatDateValue(line.neededByDate, { locale, numerals })}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <ul className="space-y-2 sm:hidden">
            {ver.lines.map((line) => (
              <li key={line.id} className="rounded-md border border-border p-3 text-ui">
                <div className="flex items-start justify-between gap-2">
                  <div className="min-w-0">
                    <span className="num text-caption text-muted-foreground">
                      {t("lineNo")} {line.lineNo}
                    </span>
                    <p className="break-words font-medium text-foreground">{line.description}</p>
                  </div>
                  <span className="num shrink-0 font-medium text-foreground">
                    {formatCurrency(line.lineAmount, ver.currency, { locale, numerals })}
                  </span>
                </div>
                <dl className="mt-2 grid grid-cols-2 gap-x-3 gap-y-1 text-caption">
                  <div className="flex justify-between gap-2">
                    <dt className="text-muted-foreground">{t("quantity")}</dt>
                    <dd className="num">{line.quantity} {line.unitCode}</dd>
                  </div>
                  <div className="flex justify-between gap-2">
                    <dt className="text-muted-foreground">{t("unitPrice")}</dt>
                    <dd className="num">{formatCurrency(line.unitPrice, ver.currency, { locale, numerals })}</dd>
                  </div>
                  <div className="col-span-2 flex justify-between gap-2">
                    <dt className="text-muted-foreground">{t("neededBy")}</dt>
                    <dd className="num">{formatDateValue(line.neededByDate, { locale, numerals })}</dd>
                  </div>
                  <div className="col-span-2 flex justify-between gap-2">
                    <dt className="text-muted-foreground">{t("received")}</dt>
                    <dd className="num">
                      {(() => {
                        const r = receivedByLine.get(line.id);
                        if (!r) return "—";
                        return `${r.accepted}/${r.rejected}`;
                      })()}
                    </dd>
                  </div>
                  <div className="col-span-2 flex justify-between gap-2">
                    <dt className="text-muted-foreground">{t("remaining")}</dt>
                    <dd className="num">
                      {(() => {
                        const r = receivedByLine.get(line.id);
                        return Math.max(0, line.quantity - (r?.accepted ?? 0));
                      })()}
                    </dd>
                  </div>
                </dl>
              </li>
            ))}
          </ul>
        </Card>
      ) : null}

      {pend ? (
        <PurchaseOrderAmendmentPanel
          order={order}
          current={ver}
          pending={pend}
          canEdit={canAmendPermission && canReplaceAmendment(order)}
          numerals={numerals}
          onError={(err) => setActionError(err)}
          onSaved={() => setActionError(null)}
        />
      ) : null}

      <Card className="space-y-3 p-5">
        <h2 className="text-h2 text-foreground">{t("versionsTitle")}</h2>
        <ol className="space-y-2">
          {order.versions.map((version) => (
            <li key={version.id} className="flex flex-wrap items-center gap-2 text-ui">
              <span className="num font-medium text-foreground">v{version.versionNo}</span>
              <StatusChip tone={poStatusTone(version.status)}>{t(poStatusLabelKey(version.status))}</StatusChip>
              {version.changeReason ? (
                <span className="text-caption text-muted-foreground">
                  {t("changeReason")}: {version.changeReason}
                </span>
              ) : null}
              <span className="ms-auto text-caption text-muted-foreground">
                {formatDateValue(version.orderDate, { locale, numerals })}
              </span>
            </li>
          ))}
        </ol>
        {pend ? (
          <p className="text-caption text-muted-foreground">{t("pendingVersionHint")}</p>
        ) : null}
      </Card>

      <ConfirmDialog
        open={amendOpen}
        onOpenChange={setAmendOpen}
        title={t("amendTitle")}
        confirmLabel={amendMutation.isPending ? t("amending") : t("confirmAmend")}
        cancelLabel={t("cancel")}
        loading={amendMutation.isPending}
        disabled={!amendReason.trim()}
        onConfirm={() =>
          handle(async () => {
            await amendMutation.mutateAsync({
              id: order.id,
              body: { changeReason: amendReason.trim() },
              ifMatch: etagFor(order.rowVersion),
            });
            setAmendOpen(false);
            setAmendReason("");
          })
        }
      >
        <Field id="amend-reason" label={t("amendmentReason")} required>
          <Textarea id="amend-reason" value={amendReason} onChange={(e) => setAmendReason(e.target.value)} />
        </Field>
      </ConfirmDialog>

      <ConfirmDialog
        open={submitOpen}
        onOpenChange={setSubmitOpen}
        title={t("submit")}
        confirmLabel={submitMutation.isPending ? t("submitting") : t("submit")}
        cancelLabel={t("cancel")}
        loading={submitMutation.isPending}
        onConfirm={() =>
          handle(async () => {
            await submitMutation.mutateAsync({ id: order.id, ifMatch: etagFor(order.rowVersion) });
            setSubmitOpen(false);
          })
        }
      />

      <ConfirmDialog
        open={issueOpen}
        onOpenChange={setIssueOpen}
        title={t("issue")}
        confirmLabel={issueMutation.isPending ? t("issuing") : t("issue")}
        cancelLabel={t("cancel")}
        loading={issueMutation.isPending}
        onConfirm={() =>
          handle(async () => {
            await issueMutation.mutateAsync({ id: order.id, ifMatch: etagFor(order.rowVersion) });
            setIssueOpen(false);
          })
        }
      />

      <ConfirmDialog
        open={shortCloseOpen}
        onOpenChange={setShortCloseOpen}
        title={t("shortCloseTitle")}
        confirmLabel={shortCloseMutation.isPending ? t("shortClosing") : t("confirmShortClose")}
        cancelLabel={t("cancel")}
        tone="danger"
        loading={shortCloseMutation.isPending}
        disabled={!shortCloseReason.trim()}
        onConfirm={() =>
          handle(async () => {
            await shortCloseMutation.mutateAsync({
              id: order.id,
              body: { reason: shortCloseReason.trim() },
              ifMatch: etagFor(order.rowVersion),
            });
            setShortCloseOpen(false);
            setShortCloseReason("");
          })
        }
      >
        <Field id="short-close-reason" label={t("reason")} required>
          <Textarea
            id="short-close-reason"
            value={shortCloseReason}
            onChange={(e) => setShortCloseReason(e.target.value)}
          />
        </Field>
      </ConfirmDialog>

      <ConfirmDialog
        open={cancelOpen}
        onOpenChange={setCancelOpen}
        title={t("cancelTitle")}
        confirmLabel={cancelMutation.isPending ? t("cancelling") : t("confirmCancel")}
        cancelLabel={t("cancel")}
        tone="danger"
        loading={cancelMutation.isPending}
        disabled={!cancelReason.trim()}
        onConfirm={() =>
          handle(async () => {
            await cancelMutation.mutateAsync({
              id: order.id,
              body: { reason: cancelReason.trim() },
              ifMatch: etagFor(order.rowVersion),
            });
            setCancelOpen(false);
            setCancelReason("");
          })
        }
      >
        <Field id="cancel-reason" label={t("reason")} required>
          <Textarea id="cancel-reason" value={cancelReason} onChange={(e) => setCancelReason(e.target.value)} />
        </Field>
      </ConfirmDialog>
    </>
  );
}
