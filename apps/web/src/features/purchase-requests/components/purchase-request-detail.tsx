"use client";

import { useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { ApprovalBar } from "@/features/approvals/approval-bar";
import { RecordHeader } from "@/components/shell/record-header";
import { AlertTriangle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Textarea } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PERMISSIONS } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useUserDirectory } from "@/features/users/use-user-directory";
import { useProjectWorkPackages } from "@/features/work-packages/queries";
import { useCostCodeTree } from "@/features/cost-codes/queries";
import type { CostCodeItem } from "@/features/cost-codes/api";
import type { ZoneItem } from "@/features/zones/api";
import { useProjectZones } from "@/features/zones/queries";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { uploadPlatformFile, getFileDownloadUrl } from "@/lib/api/files";
import {
  canCancelPurchaseRequest,
  canSubmitPurchaseRequest,
  hasAnyUnpricedLine,
  purchaseRequestLineTotal,
  purchaseRequestStatusLabelKey,
} from "../model";
import { listRfqs } from "@/features/rfqs/api";
import { listPurchaseOrders } from "@/features/purchase-orders/api";
import { getSiteRequest } from "@/features/site-requests/api";
import { ProcurementJourney } from "@/features/procurement-journey/procurement-journey";
import { rfqStatusLabelKey, rfqStatusTone } from "@/features/rfqs/model";
import { useCancelPurchaseRequest, usePurchaseRequest, useSubmitPurchaseRequest } from "../queries";

export function PurchaseRequestDetail({ requestId }: { requestId: string }) {
  const t = useTranslations("purchaseRequests");
  const tRfqs = useTranslations("rfqs");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { can, user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { push } = useToast();

  const query = usePurchaseRequest(requestId);
  const submitMutation = useSubmitPurchaseRequest();
  const cancelMutation = useCancelPurchaseRequest();
  const [actionError, setActionError] = useState<string | null>(null);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [cancelReason, setCancelReason] = useState("");
  const [cancelReasonError, setCancelReasonError] = useState<string | null>(null);
  const [uploading, setUploading] = useState(false);
  const fileInputRef = useRef<HTMLInputElement>(null);

  const canCreate = can(PERMISSIONS.PROCUREMENT_PR_CREATE);
  const canCreateRfq = can(PERMISSIONS.PROCUREMENT_RFQ_CREATE);
  const request = query.data;
  const { resolveUserName } = useUserDirectory();
  const wpQuery = useProjectWorkPackages(request?.projectId);
  const ccQuery = useCostCodeTree();
  const zoneQuery = useProjectZones(request?.projectId);

  const relatedRfqsQuery = useQuery({
    queryKey: ["purchase-requests", "related-rfqs", user?.tenantId, request?.projectId, requestId],
    queryFn: ({ signal }) => listRfqs(request!.projectId, { pageSize: 100 }, signal),
    enabled: Boolean(user?.tenantId && request?.projectId),
  });
  const relatedRfqs = (relatedRfqsQuery.data?.items ?? []).filter((rfq) =>
    rfq.lines.some((line) => request?.lines.some((prLine) => prLine.id === line.purchaseRequestLineId)),
  );

  const siteRequestQuery = useQuery({
    queryKey: ["site-requests", user?.tenantId, request?.siteRequestId],
    queryFn: ({ signal }) => getSiteRequest(request!.siteRequestId!, signal),
    enabled: Boolean(user?.tenantId && request?.siteRequestId),
  });

  const relatedPosQuery = useQuery({
    queryKey: ["purchase-requests", "related-pos", user?.tenantId, request?.projectId, requestId],
    queryFn: ({ signal }) => listPurchaseOrders(request!.projectId, { pageSize: 100 }, signal),
    enabled: Boolean(user?.tenantId && request?.projectId),
  });
  const relatedPos = (relatedPosQuery.data?.data?.items ?? []).filter(
    (po: { sourcePurchaseRequestId?: string | null }) => po.sourcePurchaseRequestId === request?.id,
  );

  const wpNameById = new Map(
    (wpQuery.data?.data?.items ?? []).map((wp) => [wp.id, wp.code ?? wp.nameEn ?? wp.nameAr ?? wp.id]),
  );
  const ccNameById = new Map(
    (ccQuery.data?.data ?? []).map((c: CostCodeItem) => [c.id, c.code ?? c.nameEn ?? c.nameAr ?? c.id]),
  );
  const zoneNameById = new Map(
    (zoneQuery.data?.data ?? []).map((z: ZoneItem) => [z.id, z.nameEn ?? z.nameAr ?? z.code ?? z.id]),
  );

  if (query.isLoading) {
    return (
      <div className="space-y-3" role="status" aria-live="polite">
        <Card className="h-24 animate-pulse" />
        <Card className="h-56 animate-pulse" />
      </div>
    );
  }

  if (query.isError || !request) {
    return (
      <EmptyState
        icon={<AlertTriangle className="h-6 w-6" />}
        title={t("emptyTitle")}
        description={t("emptyBody")}
        action={
          <Button variant="outline" onClick={() => query.refetch()}>
            {tCommon("retry")}
          </Button>
        }
      />
    );
  }

  const currency = request.currency ?? "";
  const partialPricing = hasAnyUnpricedLine(request.lines);
  const requiredBy = request.lines.reduce<string | null>((min, line) => {
    if (!line.neededByDate) return min;
    if (!min || line.neededByDate < min) return line.neededByDate;
    return min;
  }, null);
  const firstWorkPackageId = request.lines.find((l) => l.workPackageId)?.workPackageId ?? null;
  const firstCostCodeId = request.lines.find((l) => l.costCodeId)?.costCodeId ?? null;
  const firstZoneId = request.lines.find((l) => l.zoneId)?.zoneId ?? null;

  const handleSubmit = () => {
    setActionError(null);
    submitMutation.mutate(request.id, {
      onSuccess: () => push(t("submittedOk"), "ok"),
      onError: (error) => setActionError(tErrors(resolveErrorKey(error))),
    });
  };

  const handleCancel = () => {
    const trimmed = cancelReason.trim();
    if (!trimmed) {
      setCancelReasonError(t("reasonRequired"));
      return;
    }
    setActionError(null);
    cancelMutation.mutate(
      { id: request.id, reason: trimmed },
      {
        onSuccess: () => {
          push(t("cancelledOk"), "ok");
          setCancelOpen(false);
          setCancelReason("");
          setCancelReasonError(null);
        },
        onError: (error) => setActionError(tErrors(resolveErrorKey(error))),
      },
    );
  };

  const handleUpload = async (event: React.ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    if (!file) return;
    setActionError(null);
    setUploading(true);
    try {
      await uploadPlatformFile(file, {
        projectId: request.projectId,
        entityType: "procurement.purchase_request",
        entityId: request.id,
        category: "evidence",
      });
      await query.refetch();
      push(t("uploadedOk"), "ok");
    } catch (error) {
      setActionError(tErrors(resolveErrorKey(error)));
    } finally {
      setUploading(false);
      if (fileInputRef.current) fileInputRef.current.value = "";
    }
  };

  const handleDownload = async (fileId: string) => {
    try {
      const res = await getFileDownloadUrl(fileId);
      window.open(res.url, "_blank", "noopener,noreferrer");
    } catch (error) {
      setActionError(tErrors(resolveErrorKey(error)));
    }
  };

  return (
    <div className="space-y-4">
      {actionError ? (
        <Card className="flex items-start gap-2 border-s-4 border-danger-700 p-4 text-ui text-danger-900">
          <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
          <span role="alert">{actionError}</span>
        </Card>
      ) : null}

      <RecordHeader
        title={request.prNumber ?? request.id.slice(0, 8)}
        status={request.status}
        statusLabel={t(purchaseRequestStatusLabelKey(request.status))}
        owner={request.requestedBy ? resolveUserName(request.requestedBy) : undefined}
        dates={requiredBy ? [{ label: t("requiredBy"), value: requiredBy }] : undefined}
      />

      <ProcurementJourney
        stages={[
          {
            key: "site-request",
            label: "Site request",
            href: request.siteRequestId ? `/site/requests/${request.siteRequestId}` : null,
            recordLabel: request.siteRequestId ? request.siteRequestId.slice(0, 8) : null,
            status: request.siteRequestId
              ? siteRequestQuery.data?.data?.status === "confirmed"
                ? "completed"
                : siteRequestQuery.data?.data?.status === "rejected" ||
                    siteRequestQuery.data?.data?.status === "cancelled" ||
                    siteRequestQuery.data?.data?.status === "returned"
                  ? "blocked"
                  : "in_progress"
              : "not_created",
          },
          {
            key: "purchase-request",
            label: "Purchase request",
            href: `/procurement/purchase-requests/${request.id}`,
            recordLabel: request.prNumber ?? request.id.slice(0, 8),
            status:
              request.status === "approved" || request.status === "closed"
                ? "completed"
                : request.status === "rejected" || request.status === "cancelled"
                  ? "blocked"
                  : "in_progress",
          },
          {
            key: "rfq",
            label: "RFQ",
            href: relatedRfqs[0] ? `/procurement/rfqs/${relatedRfqs[0].id}` : null,
            recordLabel: relatedRfqs.length
              ? relatedRfqs.length === 1
                ? (relatedRfqs[0].rfqNumber ?? relatedRfqs[0].id.slice(0, 8))
                : `${relatedRfqs.length} RFQs`
              : null,
            status: relatedRfqs.length
              ? relatedRfqs.some((r) => r.status === "awarded")
                ? "completed"
                : relatedRfqs.every((r) => r.status === "cancelled")
                  ? "blocked"
                  : "in_progress"
              : "not_created",
          },
          {
            key: "purchase-order",
            label: "Purchase order",
            href: relatedPos[0] ? `/procurement/purchase-orders/${relatedPos[0].id}` : null,
            recordLabel: relatedPos.length
              ? relatedPos.length === 1
                ? (relatedPos[0].poNumber ?? relatedPos[0].id.slice(0, 8))
                : `${relatedPos.length} POs`
              : null,
            status: relatedPos.length
              ? relatedPos.some((po) => po.status === "issued" || po.status === "closed")
                ? "completed"
                : relatedPos.every((po) => po.status === "cancelled")
                  ? "blocked"
                  : "in_progress"
              : "not_created",
          },
          { key: "goods-receipt", label: "Goods receipt", status: "not_created" },
          { key: "supplier-invoice", label: "Supplier invoice", status: "not_created" },
          { key: "payment", label: "Payment", status: "not_created" },
        ]}
      />

      <Card className="space-y-3 p-5">
        <div className="grid gap-3 sm:grid-cols-2">
          <div>
            <Overline>{t("priority")}</Overline>
            <Chip tone={request.priority === "urgent" ? "warn" : "neutral"} marker={false}>
              {request.priority === "urgent" ? t("priorityUrgent") : t("priorityNormal")}
            </Chip>
          </div>
          <div>
            <Overline>{t("currency")}</Overline>
            <p className="text-ui text-foreground">{currency}</p>
          </div>
          {request.budgetStatus ? (
            <div>
              <Overline>{t("budgetStatus")}</Overline>
              <p className="text-ui text-foreground">{request.budgetStatus}</p>
            </div>
          ) : null}
          {request.sourcingRoute ? (
            <div>
              <Overline>{t("sourcingRoute")}</Overline>
              <Chip tone="info" marker={false}>{request.sourcingRoute}</Chip>
            </div>
          ) : null}
          {request.estimatedAmount !== null ? (
            <div>
              <Overline>{t("estimatedAmount")}</Overline>
              <p className="num text-ui font-medium text-foreground">
                {formatCurrency(request.estimatedAmount, currency || "USD", { locale, numerals })}
              </p>
            </div>
          ) : null}
          {request.requestedBy ? (
            <div>
              <Overline>{t("requester")}</Overline>
              <p className="text-ui text-foreground">{resolveUserName(request.requestedBy)}</p>
            </div>
          ) : null}
          {firstWorkPackageId ? (
            <div>
              <Overline>{t("workPackage")}</Overline>
              <p className="text-ui text-foreground">{wpNameById.get(firstWorkPackageId) ?? firstWorkPackageId.slice(0, 8)}</p>
            </div>
          ) : null}
          {firstCostCodeId ? (
            <div>
              <Overline>{t("costCode")}</Overline>
              <p className="text-ui text-foreground">{ccNameById.get(firstCostCodeId) ?? firstCostCodeId.slice(0, 8)}</p>
            </div>
          ) : null}
          {firstZoneId ? (
            <div>
              <Overline>{t("zone")}</Overline>
              <p className="text-ui text-foreground">{zoneNameById.get(firstZoneId) ?? firstZoneId.slice(0, 8)}</p>
            </div>
          ) : null}
          {request.notes ? (
            <div className="sm:col-span-2">
              <Overline>{t("notes")}</Overline>
              <p className="text-ui text-foreground">{request.notes}</p>
            </div>
          ) : null}
          {request.rejectionReason ? (
            <div className="sm:col-span-2">
              <Overline>{t("rejectionReason")}</Overline>
              <p className="text-ui text-danger-900">{request.rejectionReason}</p>
            </div>
          ) : null}
        </div>

        {request.approvalInstanceId ? (
          <ApprovalBar instanceId={request.approvalInstanceId} onDecided={() => void query.refetch()} />
        ) : null}

        <div className="flex flex-wrap gap-2 pt-1">
          {request.approvalInstanceId ? (
            <Link
              href={`/system/approvals/instances/${request.approvalInstanceId}`}
              className="inline-flex h-9 items-center rounded-md border border-border px-3 text-ui font-medium text-primary hover:bg-hover"
            >
              {t("viewApproval")}
            </Link>
          ) : null}
          {request.siteRequestId ? (
            <Link
              href={`/site/requests/${request.siteRequestId}`}
              className="inline-flex h-9 items-center rounded-md border border-border px-3 text-ui font-medium text-primary hover:bg-hover"
            >
              {t("sourceSiteRequest")}
            </Link>
          ) : null}
          {canCreate && request.status === "draft" ? (
            <Link
              href={`/procurement/purchase-requests/${request.id}/edit`}
              className="inline-flex h-9 items-center rounded-md border border-border px-3 text-ui font-medium text-primary hover:bg-hover"
            >
              {t("editDraft")}
            </Link>
          ) : null}
          {canCreate && canSubmitPurchaseRequest(request.status) ? (
            <Button size="sm" disabled={submitMutation.isPending} onClick={handleSubmit}>
              {submitMutation.isPending ? t("submitting") : t("submit")}
            </Button>
          ) : null}
          {canCreate && canCancelPurchaseRequest(request.status) ? (
            <Button
              size="sm"
              variant="ghost"
              disabled={cancelMutation.isPending}
              onClick={() => {
                setCancelReason("");
                setCancelReasonError(null);
                setCancelOpen(true);
              }}
            >
              {t("cancelRequest")}
            </Button>
          ) : null}
          {canCreateRfq && (request.status === "approved" || request.status === "partly_ordered") && request.lines.length > 0 ? (
            <Link
              href={`/procurement/rfqs/new?purchaseRequestId=${request.id}`}
              className="inline-flex h-9 items-center rounded-md border border-border px-3 text-ui font-medium text-primary hover:bg-hover"
            >
              {t("createRfq")}
            </Link>
          ) : null}
        </div>
      </Card>

      <Card className="space-y-2 p-5">
        <h2 className="text-h2 text-foreground">{t("lines")}</h2>
        {request.lines.length === 0 ? (
          <EmptyState title={t("lines")} />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full min-w-[640px] border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-caption text-muted-foreground">
                  <th className="px-3 py-2 text-start font-medium">#</th>
                  <th className="px-3 py-2 text-start font-medium">{t("itemDescription")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("quantity")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("unitPrice")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("neededBy")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("lineTotal")}</th>
                </tr>
              </thead>
              <tbody>
                {request.lines.map((line, idx) => {
                  const lineTotal = purchaseRequestLineTotal(line);
                  return (
                    <tr key={line.id} className="border-b border-border last:border-0">
                      <td className="px-3 py-2"><span className="num">{idx + 1}</span></td>
                      <td className="px-3 py-2">{line.itemDescription}</td>
                      <td className="px-3 py-2"><span className="num">{line.quantity} {line.unitCode}</span></td>
                      <td className="px-3 py-2"><span className="num">{line.estimatedUnitPrice === null || line.estimatedUnitPrice === undefined
                          ? "—"
                          : formatCurrency(line.estimatedUnitPrice, currency || "USD", { locale, numerals })}</span></td>
                      <td className="px-3 py-2">
                        {line.neededByDate ? formatDateValue(line.neededByDate, { locale, numerals }) : "—"}
                      </td>
                      <td className="px-3 py-2"><span className="num">{lineTotal === null
                          ? "—"
                          : formatCurrency(lineTotal, currency || "USD", { locale, numerals })}</span></td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
        {partialPricing ? (
          <p className="text-caption text-muted-foreground">{t("pricingHidden")}</p>
        ) : null}
      </Card>

      {relatedRfqs.length > 0 ? (
        <Card className="space-y-2 p-5">
          <h2 className="text-h2 text-foreground">{t("relatedRfqs")}</h2>
          <div className="space-y-2">
            {relatedRfqs.map((rfq) => (
              <div key={rfq.id} className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-border px-3 py-2">
                <div className="flex items-center gap-2">
                  <span className="text-ui font-medium text-foreground">{rfq.rfqNumber}</span>
                  <StatusChip tone={rfqStatusTone(rfq.status)}>{tRfqs(rfqStatusLabelKey(rfq.status))}</StatusChip>
                </div>
                <Link href={`/procurement/rfqs/${rfq.id}`} className="text-ui font-medium text-primary hover:underline">
                  {t("viewRfq")}
                </Link>
              </div>
            ))}
          </div>
        </Card>
      ) : null}

      <Card className="space-y-2 p-5">
        <div className="flex items-center justify-between gap-2">
          <h2 className="text-h2 text-foreground">{t("attachments")}</h2>
          {canCreate ? (
            <label className="inline-flex h-9 cursor-pointer items-center rounded-md border border-border px-3 text-ui font-medium text-primary hover:bg-hover">
              {uploading ? t("submitting") : t("uploadAttachment")}
              <input
                ref={fileInputRef}
                type="file"
                className="hidden"
                onChange={handleUpload}
                disabled={uploading}
              />
            </label>
          ) : null}
        </div>
        {(request.attachments?.length ?? 0) === 0 ? (
          <p className="text-caption text-muted-foreground">{t("noAttachments")}</p>
        ) : (
          <div className="space-y-2">
            {request.attachments?.map((att) => (
              <div key={att.id} className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-border px-3 py-2">
                <div className="flex items-center gap-2">
                  <span className="text-ui font-medium text-foreground">{att.fileName}</span>
                  <span className="text-caption text-muted-foreground">
                    {formatDateValue(att.uploadedAt, { locale, numerals })}
                  </span>
                </div>
                <Button size="sm" variant="outline" onClick={() => handleDownload(att.id)}>
                  {t("viewAttachment")}
                </Button>
              </div>
            ))}
          </div>
        )}
      </Card>

      <Card className="space-y-2 p-5">
        <h2 className="text-h2 text-foreground">{t("activityHistory")}</h2>
        {(request.activity?.length ?? 0) === 0 ? (
          <p className="text-caption text-muted-foreground">{t("noActivity")}</p>
        ) : (
          <ol className="space-y-2">
            {request.activity?.map((entry) => (
              <li key={entry.id} className="rounded-md border border-border px-3 py-2 text-ui">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <span className="font-medium text-foreground">{entry.action}</span>
                  <span className="text-caption text-muted-foreground">
                    {formatDateValue(entry.at, { locale, numerals })}
                  </span>
                </div>
                {entry.actorId ? (
                  <p className="text-caption text-muted-foreground">
                    {resolveUserName(entry.actorId)}
                  </p>
                ) : null}
                {entry.note ? (
                  <p className="mt-1 text-caption text-muted-foreground">{entry.note}</p>
                ) : null}
              </li>
            ))}
          </ol>
        )}
      </Card>

      <ConfirmDialog
        open={cancelOpen}
        onOpenChange={(open) => {
          setCancelOpen(open);
          if (!open) {
            setCancelReason("");
            setCancelReasonError(null);
          }
        }}
        title={t("cancelTitle")}
        description={t("cancelBody")}
        confirmLabel={t("cancelRequest")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={cancelMutation.isPending}
        onConfirm={handleCancel}
      >
        <Field id="purchase-request-cancel-reason" label={t("reason")} required error={cancelReasonError ?? undefined}>
          <Textarea
            id="purchase-request-cancel-reason"
            value={cancelReason}
            onChange={(event) => {
              setCancelReason(event.target.value);
              if (event.target.value.trim()) setCancelReasonError(null);
            }}
          />
        </Field>
      </ConfirmDialog>
    </div>
  );
}
