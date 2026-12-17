"use client";

import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { AlertTriangle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PERMISSIONS } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { canSubmitPurchaseRequest,
  hasAnyUnpricedLine,
  purchaseRequestLineTotal,
  purchaseRequestStatusLabelKey,
} from "../model";
import { listRfqs } from "@/features/rfqs/api";
import { rfqStatusLabelKey, rfqStatusTone } from "@/features/rfqs/model";
import { usePurchaseRequest, useSubmitPurchaseRequest } from "../queries";
import { purchaseRequestStatusTone } from "../status";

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
  const [actionError, setActionError] = useState<string | null>(null);

  const canCreate = can(PERMISSIONS.PROCUREMENT_PR_CREATE);
  const canCreateRfq = can(PERMISSIONS.PROCUREMENT_RFQ_CREATE);
  const request = query.data;

  const relatedRfqsQuery = useQuery({
    queryKey: ["purchase-requests", "related-rfqs", user?.tenantId, request?.projectId, requestId],
    queryFn: ({ signal }) => listRfqs(request!.projectId, { pageSize: 100 }, signal),
    enabled: Boolean(user?.tenantId && request?.projectId),
  });
  const relatedRfqs = (relatedRfqsQuery.data?.items ?? []).filter((rfq) =>
    rfq.lines.some((line) => request?.lines.some((prLine) => prLine.id === line.purchaseRequestLineId)),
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

  const handleSubmit = () => {
    setActionError(null);
    submitMutation.mutate(request.id, {
      onSuccess: () => push(t("submittedOk"), "ok"),
      onError: (error) => setActionError(tErrors(resolveErrorKey(error))),
    });
  };

  return (
    <div className="space-y-4">
      {actionError ? (
        <Card className="flex items-start gap-2 border-s-4 border-danger-700 p-4 text-ui text-danger-900">
          <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
          <span role="alert">{actionError}</span>
        </Card>
      ) : null}

      <Card className="space-y-3 p-5">
        <div className="grid gap-3 sm:grid-cols-2">
          <div>
            <Overline>{t("prNumber")}</Overline>
            <p className="num text-ui font-medium text-foreground">
              {request.prNumber ?? request.id.slice(0, 8)}
            </p>
          </div>
          <div>
            <Overline>{t("status")}</Overline>
            <StatusChip tone={purchaseRequestStatusTone(request.status)}>
              {t(purchaseRequestStatusLabelKey(request.status))}
            </StatusChip>
          </div>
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
          {request.estimatedAmount !== null ? (
            <div>
              <Overline>{t("estimatedAmount")}</Overline>
              <p className="num text-ui font-medium text-foreground">
                {formatCurrency(request.estimatedAmount, currency || "USD", { locale, numerals })}
              </p>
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
                      <td className="num px-3 py-2">{idx + 1}</td>
                      <td className="px-3 py-2">{line.itemDescription}</td>
                      <td className="num px-3 py-2">
                        {line.quantity} {line.unitCode}
                      </td>
                      <td className="num px-3 py-2">
                        {line.estimatedUnitPrice === null || line.estimatedUnitPrice === undefined
                          ? "—"
                          : formatCurrency(line.estimatedUnitPrice, currency || "USD", { locale, numerals })}
                      </td>
                      <td className="px-3 py-2">
                        {line.neededByDate ? formatDateValue(line.neededByDate, { locale, numerals }) : "—"}
                      </td>
                      <td className="num px-3 py-2">
                        {lineTotal === null
                          ? "—"
                          : formatCurrency(lineTotal, currency || "USD", { locale, numerals })}
                      </td>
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
    </div>
  );
}
