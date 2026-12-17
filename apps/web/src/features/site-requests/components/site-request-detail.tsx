"use client";

import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "@/i18n/navigation";
import { AlertTriangle, ArrowLeft, Check, RotateCcw, X } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { EmptyState } from "@/components/ui/empty-state";
import { Checkbox, Field, Textarea } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue } from "@/lib/format";
import {
  canCancel,
  canDecide,
  canSubmit,
  etagFor,
  hasUnpricedLines,
  requestTotal,
} from "../model";
import {
  useCancelSiteRequest,
  useConfirmSiteRequest,
  useRejectSiteRequest,
  useReturnSiteRequest,
  useSiteRequest,
  useSubmitSiteRequest,
} from "../queries";
import { priorityLabelKey, priorityTone, statusLabelKey, statusTone, typeLabelKey } from "../status";

type DecisionKind = "submit" | "confirm" | "return" | "reject" | "cancel";

export function SiteRequestDetail({ requestId }: { requestId: string }) {
  const t = useTranslations("siteRequests");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { can, user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { push } = useToast();
  const router = useRouter();

  const query = useSiteRequest(requestId);
  const projectId = query.data?.data?.projectId ?? "";
  const submitMutation = useSubmitSiteRequest(projectId);
  const confirmMutation = useConfirmSiteRequest(projectId);
  const returnMutation = useReturnSiteRequest(projectId);
  const rejectMutation = useRejectSiteRequest(projectId);
  const cancelMutation = useCancelSiteRequest(projectId);

  const [decision, setDecision] = useState<DecisionKind | null>(null);
  const [overBudget, setOverBudget] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);

  const needsReason =
    decision === "return" || decision === "reject" || decision === "cancel";

  const reasonSchema = z.object({ reason: z.string() }).superRefine((data, ctx) => {
    if (needsReason && !data.reason.trim()) {
      ctx.addIssue({ code: z.ZodIssueCode.custom, message: t("reasonRequired"), path: ["reason"] });
    }
  });

  const {
    register,
    formState: { errors },
    trigger,
    reset,
    getValues,
  } = useForm<{ reason: string }>({
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(reasonSchema as any),
    defaultValues: { reason: "" },
  });

  const request = query.data?.data;
  const canCreate = can(PERMISSIONS.SITE_REQUEST_CREATE);
  const canConfirm = can(PERMISSIONS.SITE_REQUEST_CONFIRM);

  const goBack = () => router.push("/site/requests");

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
        title={t("notFoundTitle")}
        description={t("notFoundBody")}
        action={
          <Button variant="outline" size="sm" onClick={goBack}>
            {t("backToList")}
          </Button>
        }
      />
    );
  }

  const ifMatch = etagFor(request.rowVersion);
  const total = requestTotal(request.lines);
  const partial = hasUnpricedLines(request.lines);

  const closeDecision = () => {
    setDecision(null);
    reset();
    setOverBudget(false);
  };

  const fail = (error: unknown) => {
    setActionError(tErrors(resolveErrorKey(error)));
  };

  const handleDecision = async () => {
    setActionError(null);
    if (decision === "submit") {
      submitMutation.mutate(
        { id: request.id, ifMatch },
        {
          onSuccess: () => {
            push(t("submittedOk"), "ok");
            closeDecision();
          },
          onError: fail,
        },
      );
      return;
    }

    if (decision === "confirm") {
      confirmMutation.mutate(
        {
          id: request.id,
          ifMatch,
          body: {
            overBudgetAcknowledged: overBudget,
            lines: request.lines.map((line) => ({
              lineId: line.id,
              quantity: line.quantity,
              neededByDate: line.neededByDate,
            })),
          },
        },
        {
          onSuccess: () => {
            push(t("confirmedOk"), "ok");
            closeDecision();
          },
          onError: fail,
        },
      );
      return;
    }

    if (needsReason) {
      const valid = await trigger("reason");
      if (!valid) return;
      const body = { reason: getValues("reason").trim() };
      const mutation =
        decision === "return" ? returnMutation : decision === "reject" ? rejectMutation : cancelMutation;
      const okMessage =
        decision === "return" ? t("returnedOk") : decision === "reject" ? t("rejectedOk") : t("cancelledOk");

      mutation.mutate(
        { id: request.id, body, ifMatch },
        {
          onSuccess: () => {
            push(okMessage, "ok");
            closeDecision();
          },
          onError: fail,
        },
      );
    }
  };

  const pending =
    submitMutation.isPending ||
    confirmMutation.isPending ||
    returnMutation.isPending ||
    rejectMutation.isPending ||
    cancelMutation.isPending;

  const decisionCopy: Record<DecisionKind, { title: string; body: string; confirm: string; tone: "primary" | "danger" }> = {
    submit: { title: t("submit"), body: t("submitBody"), confirm: t("submit"), tone: "primary" },
    confirm: { title: t("confirmTitle"), body: t("confirmBody"), confirm: t("confirm"), tone: "primary" },
    return: { title: t("returnTitle"), body: t("returnBody"), confirm: t("return"), tone: "primary" },
    reject: { title: t("rejectTitle"), body: t("rejectBody"), confirm: t("reject"), tone: "danger" },
    cancel: { title: t("cancelTitle"), body: t("cancelBody"), confirm: t("cancelRequest"), tone: "danger" },
  };


  return (
    <>
      <div className="space-y-5">
        <Button variant="ghost" size="sm" onClick={goBack}>
          <ArrowLeft className="h-3.5 w-3.5 rtl:rotate-180" />
          {t("backToList")}
        </Button>

        <PageHeader
          title={request.requestNo}
          subtitle={t("detailTitle")}
          actions={
            <div className="flex flex-wrap items-center gap-2">
              {canCreate && canSubmit(request) ? (
                <Button onClick={() => setDecision("submit")} disabled={pending}>
                  <Check className="h-4 w-4" />
                  {t("submit")}
                </Button>
              ) : null}
              {canConfirm && canDecide(request) ? (
                <>
                  <Button onClick={() => setDecision("confirm")} disabled={pending}>
                    <Check className="h-4 w-4" />
                    {t("confirm")}
                  </Button>
                  <Button variant="outline" onClick={() => setDecision("return")} disabled={pending}>
                    <RotateCcw className="h-4 w-4" />
                    {t("return")}
                  </Button>
                  <Button variant="danger" onClick={() => setDecision("reject")} disabled={pending}>
                    <X className="h-4 w-4" />
                    {t("reject")}
                  </Button>
                </>
              ) : null}
              {canCreate && canCancel(request) ? (
                <Button variant="ghost" onClick={() => setDecision("cancel")} disabled={pending}>
                  {t("cancelRequest")}
                </Button>
              ) : null}
            </div>
          }
        />

        {actionError ? (
          <Card className="flex items-start gap-2 border-s-4 border-danger-700 p-4 text-ui text-danger-900">
            <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
            <span role="alert">{actionError}</span>
          </Card>
        ) : null}

        <Card className="grid gap-4 p-5 sm:grid-cols-2 lg:grid-cols-4">
          <div>
            <div className="text-caption text-muted-foreground">{t("status")}</div>
            <div className="mt-1">
              <StatusChip tone={statusTone(request.status)}>{t(statusLabelKey(request.status))}</StatusChip>
            </div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("priority")}</div>
            <div className="mt-1">
              <Chip tone={priorityTone(request.priority)}>{t(priorityLabelKey(request.priority))}</Chip>
            </div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("type")}</div>
            <div className="mt-1 text-ui text-foreground">
              {t(typeLabelKey(request.requestType))}
            </div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("neededBy")}</div>
            <div className="mt-1 text-ui text-foreground">
              {formatDateValue(request.neededByDate, { locale, numerals })}
            </div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("total")}</div>
            <div className="mt-1 text-ui text-foreground">
              {total == null
                ? t("pricingHidden")
                : `${formatCurrency(total, request.currency, { locale, numerals })}${partial ? ` · ${t("partialTotal")}` : ""}`}
            </div>
          </div>
          <div>
            <div className="text-caption text-muted-foreground">{t("requestedBy")}</div>
            <div className="mt-1 font-mono text-caption text-foreground">{request.requestedBy}</div>
          </div>
          {request.confirmedBy ? (
            <div>
              <div className="text-caption text-muted-foreground">{t("confirmedBy")}</div>
              <div className="mt-1 font-mono text-caption text-foreground">{request.confirmedBy}</div>
            </div>
          ) : null}
        </Card>

        {request.decisionNote ? (
          <Card className="space-y-1 p-4">
            <div className="text-caption text-muted-foreground">{t("decisionNote")}</div>
            <p className="text-ui text-foreground">{request.decisionNote}</p>
          </Card>
        ) : null}

        {request.notes ? (
          <Card className="space-y-1 p-4">
            <div className="text-caption text-muted-foreground">{t("notes")}</div>
            <p className="text-ui text-foreground">{request.notes}</p>
          </Card>
        ) : null}

        <Card className="overflow-hidden">
          <div className="border-b border-border px-4 py-3">
            <h2 className="text-h2 text-foreground">{t("lineItems")}</h2>
          </div>
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-caption text-muted-foreground">
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">#</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("itemDescription")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("quantity")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("unit")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("unitPrice")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("lineNeededBy")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("lineTotal")}</th>
                </tr>
              </thead>
              <tbody>
                {request.lines.map((line) => (
                  <tr key={line.id} className="border-b border-border last:border-0">
                    <td className="px-4 py-3 text-muted-foreground">{line.lineNo}</td>
                    <td className="px-4 py-3 text-foreground">
                      {line.itemDescription ?? <span className="text-muted-foreground">—</span>}
                    </td>
                    <td className="px-4 py-3 text-foreground">{line.quantity}</td>
                    <td className="px-4 py-3 text-muted-foreground">{line.unitCode}</td>
                    <td className="px-4 py-3 text-muted-foreground">
                      {line.estimatedUnitPrice == null
                        ? t("pricingHidden")
                        : formatCurrency(line.estimatedUnitPrice, request.currency, { locale, numerals })}
                    </td>
                    <td className="px-4 py-3 text-muted-foreground">
                      {formatDateValue(line.neededByDate, { locale, numerals })}
                    </td>
                    <td className="px-4 py-3 text-foreground">
                      {line.estimatedUnitPrice == null
                        ? "—"
                        : formatCurrency(line.quantity * line.estimatedUnitPrice, request.currency, {
                            locale,
                            numerals,
                          })}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      </div>

      <ConfirmDialog
        open={decision !== null}
        onOpenChange={(open) => {
          if (!open) closeDecision();
        }}
        title={decision ? decisionCopy[decision].title : ""}
        description={decision ? decisionCopy[decision].body : undefined}
        confirmLabel={decision ? decisionCopy[decision].confirm : ""}
        cancelLabel={t("cancel")}
        tone={decision ? decisionCopy[decision].tone : "primary"}
        loading={pending}
        onConfirm={handleDecision}
      >
        {decision === "confirm" ? (
          <label className="flex items-start gap-2 text-ui text-foreground">
            <Checkbox
              className="mt-1"
              checked={overBudget}
              onCheckedChange={setOverBudget}
            />
            <span>
              {t("confirmOverBudget")}
              <span className="mt-0.5 block text-caption text-muted-foreground">{t("overBudgetHint")}</span>
            </span>
          </label>
        ) : null}

        {needsReason ? (
          <Field id="decision-reason" label={t("reason")} required error={errors.reason?.message}>
            <Textarea
              id="decision-reason"
              {...register("reason")}
            />
          </Field>
        ) : null}
      </ConfirmDialog>
    </>
  );
}
