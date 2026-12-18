"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Award, CheckCircle2, Lock, Plus, Send, XCircle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PERMISSIONS } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useUserDirectory } from "@/features/users/use-user-directory";
import { listSuppliers, type SupplierSummary } from "@/features/suppliers/api";
import { getPurchaseOrder } from "@/features/purchase-orders/api";
import { ProcurementJourney } from "@/features/procurement-journey/procurement-journey";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue, formatNumber } from "@/lib/format";
import type { RfqQuote } from "../api";
import {
  QUOTE_CHANNELS,
  canAwardRfq,
  canCancelRfq,
  canCaptureQuote,
  canCloseRfq,
  canFreezeComparison,
  canInviteRfq,
  canSendRfq,
  channelLabelKey,
  currentQuotes,
  exclusionLabelKey,
  invitationStatusLabelKey,
  invitationStatusTone,
  quoteStatusLabelKey,
  quoteStatusTone,
  rfqStatusLabelKey,
  rfqStatusTone,
  type QuoteChannel,
} from "../model";
import {
  useAddRfqInvitation,
  useAwardRfq,
  useCancelRfq,
  useCaptureRfqQuote,
  useCloseRfq,
  useExtendRfqDeadline,
  useFreezeRfqComparison,
  useReopenRfq,
  useReviseRfqQuote,
  useRfq,
  useRfqComparison,
  useSendRfq,
} from "../queries";
import { RfqQuoteForm } from "./rfq-quote-form";

export function RfqDetail({ rfqId }: { rfqId: string }) {
  const t = useTranslations("rfqs");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { can, user } = useAuth();
  const { resolveUserName } = useUserDirectory();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;
  const { push } = useToast();

  const rfqQuery = useRfq(rfqId);
  const rfq = rfqQuery.data;
  const poQuery = useQuery({
    queryKey: ["rfqs", "po", rfq?.purchaseOrderId],
    queryFn: ({ signal }) => getPurchaseOrder(rfq!.purchaseOrderId!, signal),
    enabled: Boolean(rfq?.purchaseOrderId),
  });

  const suppliersQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "suppliers", "all", ""),
    queryFn: ({ signal }) => listSuppliers(undefined, undefined, signal),
    enabled: Boolean(tenantId),
    staleTime: 60 * 1000,
  });

  const supplierMap = useMemo(() => {
    const map = new Map<string, SupplierSummary>();
    for (const s of suppliersQuery.data ?? []) map.set(s.partyId, s);
    return map;
  }, [suppliersQuery.data]);

  const supplierLabel = (supplierId: string) => {
    const s = supplierMap.get(supplierId);
    if (!s) return supplierId.slice(0, 8);
    return locale === "ar" ? s.nameAr ?? s.nameEn ?? s.partyNo : s.nameEn ?? s.nameAr ?? s.partyNo;
  };

  const hasCurrentQuotes = rfq ? currentQuotes(rfq).length > 0 : false;
  const comparisonQuery = useRfqComparison(
    rfq?.id,
    Boolean(rfq && rfq.comparison.length === 0 && hasCurrentQuotes),
  );

  const projectId = rfq?.projectId;
  const sendMutation = useSendRfq(projectId);
  const closeMutation = useCloseRfq(projectId);
  const cancelMutation = useCancelRfq(projectId);
  const extendMutation = useExtendRfqDeadline(projectId);
  const reopenMutation = useReopenRfq(projectId);
  const inviteMutation = useAddRfqInvitation(projectId);
  const captureMutation = useCaptureRfqQuote(projectId);
  const reviseMutation = useReviseRfqQuote(projectId);
  const freezeMutation = useFreezeRfqComparison(projectId);
  const awardMutation = useAwardRfq(projectId);

  const [actionError, setActionError] = useState<string | null>(null);
  const [inviteSupplierId, setInviteSupplierId] = useState("");
  const [inviteChannel, setInviteChannel] = useState<QuoteChannel>("email");
  const [quoteTarget, setQuoteTarget] = useState<{
    supplierId: string;
    existingQuote?: RfqQuote;
  } | null>(null);
  const [quoteError, setQuoteError] = useState<string | null>(null);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [cancelReason, setCancelReason] = useState("");
  const [deadlineOpen, setDeadlineOpen] = useState<"extend" | "reopen" | null>(null);
  const [newDeadline, setNewDeadline] = useState("");
  const [awardQuoteId, setAwardQuoteId] = useState("");
  const [awardReason, setAwardReason] = useState("");
  const [awardOverrideReason, setAwardOverrideReason] = useState("");

  if (rfqQuery.isLoading) {
    return (
      <div className="space-y-3" role="status" aria-live="polite">
        <Card className="h-28 animate-pulse" />
        <Card className="h-56 animate-pulse" />
      </div>
    );
  }

  if (rfqQuery.isError || !rfq) {
    return (
      <EmptyState
        icon={<AlertTriangle className="h-6 w-6" />}
        title={t("loadErrorTitle")}
        description={t("emptyBody")}
        action={
          <Button variant="outline" onClick={() => rfqQuery.refetch()}>
            {tCommon("retry")}
          </Button>
        }
      />
    );
  }

  const canCreate = can(PERMISSIONS.PROCUREMENT_RFQ_CREATE);
  const canInvite = can(PERMISSIONS.PROCUREMENT_RFQ_INVITE);
  const canCapture =
    can(PERMISSIONS.PROCUREMENT_RFQ_CAPTURE_QUOTE) ||
    can(PERMISSIONS.PROCUREMENT_RFQ_CAPTURE_LATE_QUOTE);
  const canClose = can(PERMISSIONS.PROCUREMENT_RFQ_CLOSE);
  const canAward = can(PERMISSIONS.PROCUREMENT_RFQ_AWARD);
  const canCancel = can(PERMISSIONS.PROCUREMENT_RFQ_CANCEL);
  const canViewPrices = can(PERMISSIONS.PROCUREMENT_PRICE_VIEW);

  const invitedIds = new Set(rfq.invitations.map((inv) => inv.supplierId));
  const availableSuppliers = (suppliersQuery.data ?? []).filter(
    (s) => s.status === "approved" && !invitedIds.has(s.partyId),
  );

  const comparisonRows =
    rfq.comparison.length > 0 ? rfq.comparison : comparisonQuery.data?.lines ?? [];
  const selectedComparisonRow = comparisonRows.find((r) => r.quoteId === awardQuoteId);
  const needsOverride = Boolean(
    selectedComparisonRow && selectedComparisonRow.rank !== 1,
  );

  const onMutationError = (err: unknown) => setActionError(tErrors(resolveErrorKey(err)));

  return (
    <div className="space-y-4">
      <ProcurementJourney
        stages={[
          {
            key: "purchase-request",
            label: "Purchase request",
            href: rfq?.sourcePurchaseRequestId
              ? `/procurement/purchase-requests/${rfq.sourcePurchaseRequestId}`
              : null,
            recordLabel: rfq?.sourcePurchaseRequestId?.slice(0, 8) ?? null,
            status: rfq?.sourcePurchaseRequestId ? "completed" : "not_created",
          },
          {
            key: "rfq",
            label: "RFQ",
            href: `/procurement/rfqs/${rfqId}`,
            recordLabel: rfq?.rfqNumber ?? rfqId.slice(0, 8),
            status:
              rfq?.status === "awarded"
                ? "completed"
                : rfq?.status === "cancelled"
                  ? "blocked"
                  : "in_progress",
          },
          {
            key: "purchase-order",
            label: "Purchase order",
            href: rfq?.purchaseOrderId ? `/procurement/purchase-orders/${rfq.purchaseOrderId}` : null,
            recordLabel: rfq?.purchaseOrderId?.slice(0, 8) ?? null,
            status: rfq?.purchaseOrderId
              ? (poQuery.data?.data?.status === "issued" || poQuery.data?.data?.status === "closed")
                ? "completed"
                : poQuery.data?.data?.status === "cancelled"
                  ? "blocked"
                  : "in_progress"
              : "not_created",
          },
          { key: "goods-receipt", label: "Goods receipt", status: "not_created" },
          { key: "supplier-invoice", label: "Supplier invoice", status: "not_created" },
          { key: "payment", label: "Payment", status: "not_created" },
        ]}
      />
      {actionError ? (
        <Card className="flex items-start gap-2 border-s-4 border-danger-700 p-4 text-ui text-danger-900">
          <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
          <span role="alert">{actionError}</span>
        </Card>
      ) : null}

      <Card className="space-y-4 p-5">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="grid flex-1 gap-3 sm:grid-cols-3">
            <div>
              <Overline>{t("rfqNumber")}</Overline>
              <p className="num text-ui font-medium text-foreground">{rfq.rfqNumber}</p>
            </div>
            <div>
              <Overline>{t("status")}</Overline>
              <StatusChip tone={rfqStatusTone(rfq.status)}>
                {t(rfqStatusLabelKey(rfq.status))}
              </StatusChip>
            </div>
            <div>
              <Overline>{t("deadline")}</Overline>
              <p className="num text-ui text-foreground">
                {formatDateValue(rfq.deadlineAt, { locale, numerals })}
              </p>
            </div>
            <div>
              <Overline>{t("rfqTitle")}</Overline>
              <p className="text-ui text-foreground">{rfq.title}</p>
            </div>
            {rfq.needByDate ? (
              <div>
                <Overline>{t("needByDate")}</Overline>
                <p className="num text-ui text-foreground">
                  {formatDateValue(rfq.needByDate, { locale, numerals })}
                </p>
              </div>
            ) : null}
            {rfq.purchaseOrderId ? (
              <div>
                <Overline>{t("linkedPo")}</Overline>
                <Link
                  href={`/procurement/purchase-orders/${rfq.purchaseOrderId}`}
                  className="text-ui font-medium text-primary hover:underline"
                >
                  {t("viewPo")}
                </Link>
              </div>
            ) : null}
            {rfq.sourcePurchaseRequestId ? (
              <div>
                <Overline>{t("sourcePurchaseRequest")}</Overline>
                <Link
                  href={`/procurement/purchase-requests/${rfq.sourcePurchaseRequestId}`}
                  className="text-ui font-medium text-primary hover:underline"
                >
                  {t("viewPurchaseRequest")}
                </Link>
              </div>
            ) : null}
          </div>

          <div className="flex flex-wrap gap-2">
            {canSendRfq(rfq.status) && (canCreate || canInvite) ? (
              <Button
                onClick={() => {
                  setActionError(null);
                  sendMutation.mutate(rfq.id, {
                    onSuccess: () => push(t("sentOk"), "ok"),
                    onError: onMutationError,
                  });
                }}
                disabled={sendMutation.isPending}
              >
                <Send className="h-4 w-4" aria-hidden />
                {t("sendRfq")}
              </Button>
            ) : null}

            {rfq.status === "sent" && canCreate ? (
              <Button
                variant="outline"
                onClick={() => setDeadlineOpen(deadlineOpen === "extend" ? null : "extend")}
              >
                {t("extendDeadline")}
              </Button>
            ) : null}

            {canCloseRfq(rfq.status) && canClose ? (
              <Button
                variant="outline"
                onClick={() => {
                  setActionError(null);
                  closeMutation.mutate(rfq.id, {
                    onSuccess: () => push(t("closedOk"), "ok"),
                    onError: onMutationError,
                  });
                }}
                disabled={closeMutation.isPending}
              >
                <Lock className="h-4 w-4" aria-hidden />
                {t("closeRfq")}
              </Button>
            ) : null}

            {rfq.status === "closed" && canClose ? (
              <Button
                variant="outline"
                onClick={() => setDeadlineOpen(deadlineOpen === "reopen" ? null : "reopen")}
              >
                {t("reopenRfq")}
              </Button>
            ) : null}

            {canFreezeComparison(rfq) && (canAward || canClose) ? (
              <Button
                onClick={() => {
                  setActionError(null);
                  freezeMutation.mutate(rfq.id, {
                    onSuccess: () => push(t("frozenOk"), "ok"),
                    onError: onMutationError,
                  });
                }}
                disabled={freezeMutation.isPending}
              >
                <CheckCircle2 className="h-4 w-4" aria-hidden />
                {t("freezeComparison")}
              </Button>
            ) : null}

            {canCancelRfq(rfq.status) && canCancel ? (
              <Button
                variant="outline"
                onClick={() => setCancelOpen((prev) => !prev)}
              >
                <XCircle className="h-4 w-4" aria-hidden />
                {t("cancelRfq")}
              </Button>
            ) : null}
          </div>
        </div>

        {rfq.instructions ? (
          <p className="text-caption text-muted-foreground">{rfq.instructions}</p>
        ) : null}

        {rfq.awardReason ? (
          <div className="rounded-md border border-border p-3 text-ui">
            <Overline>{t("awardReason")}</Overline>
            <p className="text-foreground">{rfq.awardReason}</p>
            {rfq.awardOverrideReason ? (
              <p className="mt-1 text-caption text-muted-foreground">
                {t("awardOverrideReason")}: {rfq.awardOverrideReason}
              </p>
            ) : null}
          </div>
        ) : null}

        {deadlineOpen ? (
          <div className="flex flex-wrap items-end gap-3 rounded-md border border-border p-3">
            <Field label={t("newDeadline")} id="rfq-new-deadline">
              <Input
                id="rfq-new-deadline"
                type="datetime-local"
                value={newDeadline}
                onChange={(e) => setNewDeadline(e.target.value)}
              />
            </Field>
            <Button
              size="sm"
              disabled={!newDeadline || extendMutation.isPending || reopenMutation.isPending}
              onClick={() => {
                setActionError(null);
                const iso = new Date(newDeadline).toISOString();
                if (deadlineOpen === "extend") {
                  extendMutation.mutate(
                    { id: rfq.id, body: { deadlineAt: iso } },
                    {
                      onSuccess: () => {
                        setDeadlineOpen(null);
                        setNewDeadline("");
                        push(t("deadlineExtendedOk"), "ok");
                      },
                      onError: onMutationError,
                    },
                  );
                } else {
                  reopenMutation.mutate(
                    { id: rfq.id, body: { deadlineAt: iso } },
                    {
                      onSuccess: () => {
                        setDeadlineOpen(null);
                        setNewDeadline("");
                        push(t("reopenedOk"), "ok");
                      },
                      onError: onMutationError,
                    },
                  );
                }
              }}
            >
              {tCommon("confirm")}
            </Button>
          </div>
        ) : null}

        {cancelOpen ? (
          <div className="space-y-3 rounded-md border border-danger-300 p-3">
            <Field label={t("cancelReason")} id="rfq-cancel-reason">
              <Textarea
                id="rfq-cancel-reason"
                rows={2}
                value={cancelReason}
                onChange={(e) => setCancelReason(e.target.value)}
              />
            </Field>
            <div className="flex justify-end gap-2">
              <Button variant="ghost" size="sm" onClick={() => setCancelOpen(false)}>
                {tCommon("cancel")}
              </Button>
              <Button
                variant="danger"
                size="sm"
                disabled={!cancelReason.trim() || cancelMutation.isPending}
                onClick={() => {
                  setActionError(null);
                  cancelMutation.mutate(
                    { id: rfq.id, body: { reason: cancelReason.trim() } },
                    {
                      onSuccess: () => {
                        setCancelOpen(false);
                        setCancelReason("");
                        push(t("cancelledOk"), "ok");
                      },
                      onError: onMutationError,
                    },
                  );
                }}
              >
                {t("confirmCancel")}
              </Button>
            </div>
          </div>
        ) : null}
      </Card>

      <Card className="space-y-3 p-5">
        <Overline>{t("linesSection")}</Overline>
        <div className="overflow-x-auto">
          <table className="w-full border-collapse text-start text-ui">
            <thead>
              <tr className="border-b border-border text-caption text-muted-foreground">
                <th className="px-3 py-2 text-start font-medium">{t("lineDescription")}</th>
                <th className="px-3 py-2 text-start font-medium">{t("lineQuantity")}</th>
                <th className="px-3 py-2 text-start font-medium">{t("unitCode")}</th>
              </tr>
            </thead>
            <tbody>
              {rfq.lines.map((line) => (
                <tr key={line.id} className="border-b border-border/60 last:border-0">
                  <td className="px-3 py-2 text-foreground">{line.description}</td>
                  <td className="num px-3 py-2 text-foreground">
                    {formatNumber(line.quantity, { locale, numerals })}
                  </td>
                  <td className="px-3 py-2 text-muted-foreground">{line.unitCode}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>

      <Card className="space-y-4 p-5">
        <Overline>{t("invitationsSection")}</Overline>
        <div className="overflow-x-auto">
          <table className="w-full border-collapse text-start text-ui">
            <thead>
              <tr className="border-b border-border text-caption text-muted-foreground">
                <th className="px-3 py-2 text-start font-medium">{t("supplier")}</th>
                <th className="px-3 py-2 text-start font-medium">{t("channel")}</th>
                <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                <th className="px-3 py-2 text-start font-medium">{t("respondedAt")}</th>
                <th className="px-3 py-2 text-end font-medium">{t("actions")}</th>
              </tr>
            </thead>
            <tbody>
              {rfq.invitations.map((inv) => (
                <tr key={inv.supplierId} className="border-b border-border/60 last:border-0">
                  <td className="px-3 py-2 font-medium text-foreground">
                    {supplierLabel(inv.supplierId)}
                  </td>
                  <td className="px-3 py-2 text-muted-foreground">
                    {t(channelLabelKey(inv.channel))}
                  </td>
                  <td className="px-3 py-2">
                    <StatusChip tone={invitationStatusTone(inv.status)}>
                      {t(invitationStatusLabelKey(inv.status))}
                    </StatusChip>
                  </td>
                  <td className="num px-3 py-2 text-muted-foreground">
                    {inv.respondedAt
                      ? formatDateValue(inv.respondedAt, { locale, numerals })
                      : "—"}
                  </td>
                  <td className="px-3 py-2 text-end">
                    {canCaptureQuote(rfq.status) && canCapture ? (
                      <Button
                        size="sm"
                        variant="outline"
                        onClick={() => {
                          setQuoteError(null);
                          setQuoteTarget({ supplierId: inv.supplierId });
                        }}
                      >
                        {t("captureQuote")}
                      </Button>
                    ) : null}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>

        {canInviteRfq(rfq.status) && canInvite && availableSuppliers.length > 0 ? (
          <div className="flex flex-wrap items-end gap-3 border-t border-border pt-3">
            <Select
              className="h-9 min-w-[220px] flex-1"
              value={inviteSupplierId}
              onChange={(e) => setInviteSupplierId(e.target.value)}
              aria-label={t("supplier")}
            >
              <option value="">{t("selectSupplier")}</option>
              {availableSuppliers.map((s) => (
                <option key={s.partyId} value={s.partyId}>
                  {supplierLabel(s.partyId)} ({s.partyNo})
                </option>
              ))}
            </Select>
            <Select
              className="h-9 w-36"
              value={inviteChannel}
              onChange={(e) => setInviteChannel(e.target.value as QuoteChannel)}
              aria-label={t("channel")}
            >
              {QUOTE_CHANNELS.map((ch) => (
                <option key={ch} value={ch}>
                  {t(channelLabelKey(ch))}
                </option>
              ))}
            </Select>
            <Button
              size="sm"
              disabled={!inviteSupplierId || inviteMutation.isPending}
              onClick={() => {
                setActionError(null);
                inviteMutation.mutate(
                  {
                    id: rfq.id,
                    body: { supplierId: inviteSupplierId, channel: inviteChannel },
                  },
                  {
                    onSuccess: () => {
                      setInviteSupplierId("");
                      push(t("invitedOk"), "ok");
                    },
                    onError: onMutationError,
                  },
                );
              }}
            >
              <Plus className="h-4 w-4" aria-hidden />
              {t("addInvitation")}
            </Button>
          </div>
        ) : null}
      </Card>

      {quoteTarget ? (
        <RfqQuoteForm
          rfq={rfq}
          supplierId={quoteTarget.supplierId}
          supplierLabel={supplierLabel(quoteTarget.supplierId)}
          existingQuote={quoteTarget.existingQuote}
          isPending={captureMutation.isPending || reviseMutation.isPending}
          errorMessage={quoteError}
          onCancel={() => {
            setQuoteTarget(null);
            setQuoteError(null);
          }}
          onSubmit={(body) => {
            setQuoteError(null);
            if (quoteTarget.existingQuote) {
              reviseMutation.mutate(
                { id: rfq.id, quoteId: quoteTarget.existingQuote.id, body },
                {
                  onSuccess: () => {
                    setQuoteTarget(null);
                    push(t("quoteSavedOk"), "ok");
                  },
                  onError: (err) => setQuoteError(tErrors(resolveErrorKey(err))),
                },
              );
            } else {
              captureMutation.mutate(
                { id: rfq.id, supplierId: quoteTarget.supplierId, body },
                {
                  onSuccess: () => {
                    setQuoteTarget(null);
                    push(t("quoteSavedOk"), "ok");
                  },
                  onError: (err) => setQuoteError(tErrors(resolveErrorKey(err))),
                },
              );
            }
          }}
        />
      ) : null}

      <Card className="space-y-3 p-5">
        <Overline>{t("quotesSection")}</Overline>
        {rfq.quotes.length === 0 ? (
          <p className="text-caption text-muted-foreground">{t("noQuotesYet")}</p>
        ) : (
          <div className="space-y-3">
            {rfq.quotes.map((quote) => (
              <div
                key={quote.id}
                className="flex flex-wrap items-center justify-between gap-3 rounded-md border border-border p-3"
              >
                <div className="space-y-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="num font-medium text-foreground">
                      {quote.quoteNumber}
                    </span>
                    <span className="text-ui text-foreground">
                      {supplierLabel(quote.supplierId)}
                    </span>
                    <StatusChip tone={quoteStatusTone(quote.status)}>
                      {t(quoteStatusLabelKey(quote.status))}
                    </StatusChip>
                    {quote.isLate ? (
                      <Chip tone="warn" marker={false}>
                        {t("lateQuote")}
                      </Chip>
                    ) : null}
                  </div>
                  <p className="num text-caption text-muted-foreground">
                    {t("revisionLabel", { rev: quote.revisionNo })} · {quote.currency} ·{" "}
                    {formatDateValue(quote.receivedOn, { locale, numerals })}
                    {quote.validUntil
                      ? ` · ${t("validUntil")}: ${formatDateValue(quote.validUntil, { locale, numerals })}`
                      : ""}
                    {` · ${t("creditDays")}: ${quote.creditDays}`}
                    {` · ${t("advancePct")}: ${quote.advancePct}%`}
                  </p>
                </div>

                {quote.isCurrent && canCaptureQuote(rfq.status) && canCapture ? (
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => {
                      setQuoteError(null);
                      setQuoteTarget({
                        supplierId: quote.supplierId,
                        existingQuote: quote,
                      });
                    }}
                  >
                    {t("reviseQuote")}
                  </Button>
                ) : null}
              </div>
            ))}
          </div>
        )}
      </Card>

      <Card className="space-y-4 p-5">
        <div className="flex items-center justify-between gap-2">
          <Overline>{t("comparisonSection")}</Overline>
          {rfq.comparison.length > 0 ? (
            <Chip tone="ok" marker={false}>
              {t("comparisonFrozen")}
            </Chip>
          ) : null}
        </div>

        {comparisonRows.length === 0 ? (
          <p className="text-caption text-muted-foreground">{t("noComparisonYet")}</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-start text-ui">
              <thead>
                <tr className="border-b border-border text-caption text-muted-foreground">
                  <th className="px-3 py-2 text-start font-medium">{t("rank")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("supplier")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("effectiveAmount")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("leadTimeDays")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("totalScore")}</th>
                  <th className="px-3 py-2 text-start font-medium">{t("evaluationNotes")}</th>
                </tr>
              </thead>
              <tbody>
                {comparisonRows.map((row) => {
                  const quote = rfq.quotes.find((q) => q.id === row.quoteId);
                  const exclKey = row.exclusionReason
                    ? exclusionLabelKey(row.exclusionReason)
                    : null;
                  return (
                    <tr key={row.quoteId} className="border-b border-border/60 last:border-0">
                      <td className="num px-3 py-2 font-medium text-foreground">
                        {row.rank ?? "—"}
                      </td>
                      <td className="px-3 py-2 text-foreground">
                        {quote ? supplierLabel(quote.supplierId) : row.quoteId.slice(0, 8)}
                      </td>
                      <td className="num px-3 py-2 text-foreground">
                        {canViewPrices
                          ? formatCurrency(
                              row.effectiveAmount,
                              quote?.currency || "SAR",
                              { locale, numerals },
                            )
                          : "—"}
                      </td>
                      <td className="num px-3 py-2 text-muted-foreground">
                        {row.leadTimeDays}
                      </td>
                      <td className="num px-3 py-2 text-foreground">
                        {row.totalScore !== null
                          ? formatNumber(row.totalScore, { locale, numerals })
                          : "—"}
                      </td>
                      <td className="px-3 py-2 text-caption text-muted-foreground">
                        {exclKey ? (
                          <Chip tone="danger" marker={false}>
                            {t(exclKey)}
                          </Chip>
                        ) : row.priceAboveRecent ? (
                          <Chip tone="warn" marker={false}>
                            {t("priceAboveRecent")}
                          </Chip>
                        ) : (
                          "—"
                        )}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}

        {canAwardRfq(rfq) && canAward ? (
          <div className="space-y-3 border-t border-border pt-4">
            <Overline>{t("awardSection")}</Overline>
            <div className="grid gap-3 sm:grid-cols-2">
              <Field label={t("selectWinningQuote")} id="award-quote">
                <Select
                  id="award-quote"
                  value={awardQuoteId}
                  onChange={(e) => setAwardQuoteId(e.target.value)}
                >
                  <option value="">{t("selectQuotePlaceholder")}</option>
                  {comparisonRows
                    .filter((row) => !row.exclusionReason)
                    .map((row) => {
                      const quote = rfq.quotes.find((q) => q.id === row.quoteId);
                      return (
                        <option key={row.quoteId} value={row.quoteId}>
                          #{row.rank ?? "—"} ·{" "}
                          {quote ? supplierLabel(quote.supplierId) : row.quoteId.slice(0, 8)}
                        </option>
                      );
                    })}
                </Select>
              </Field>

              <Field label={t("awardReason")} id="award-reason">
                <Input
                  id="award-reason"
                  value={awardReason}
                  onChange={(e) => setAwardReason(e.target.value)}
                />
              </Field>
            </div>

            {needsOverride ? (
              <Field label={t("awardOverrideReason")} id="award-override">
                <Input
                  id="award-override"
                  value={awardOverrideReason}
                  onChange={(e) => setAwardOverrideReason(e.target.value)}
                />
              </Field>
            ) : null}

            <div className="flex justify-end">
              <Button
                disabled={
                  !awardQuoteId ||
                  !awardReason.trim() ||
                  (needsOverride && !awardOverrideReason.trim()) ||
                  awardMutation.isPending
                }
                onClick={() => {
                  setActionError(null);
                  awardMutation.mutate(
                    {
                      id: rfq.id,
                      body: {
                        quoteId: awardQuoteId,
                        reason: awardReason.trim(),
                        overrideReason: needsOverride
                          ? awardOverrideReason.trim()
                          : null,
                      },
                    },
                    {
                      onSuccess: () => push(t("awardedOk"), "ok"),
                      onError: onMutationError,
                    },
                  );
                }}
              >
                <Award className="h-4 w-4" aria-hidden />
                {t("awardRfq")}
              </Button>
            </div>
          </div>
        ) : null}
      </Card>

      <Card className="space-y-2 p-5">
        <h2 className="text-h2 text-foreground">{t("activityHistory")}</h2>
        {(rfq.activity?.length ?? 0) === 0 ? (
          <p className="text-caption text-muted-foreground">{t("noActivity")}</p>
        ) : (
          <ol className="space-y-2">
            {rfq.activity?.map((entry) => {
              const actionKey = `activity${entry.action.charAt(0).toUpperCase()}${entry.action.slice(1)}`;
              let label = entry.action;
              try {
                label = (t as (key: string) => string)(actionKey);
              } catch {
                label = entry.action;
              }
              return (
                <li key={entry.id} className="rounded-md border border-border px-3 py-2 text-ui">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <span className="font-medium text-foreground">{label}</span>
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
              );
            })}
          </ol>
        )}
      </Card>
    </div>
  );
}
