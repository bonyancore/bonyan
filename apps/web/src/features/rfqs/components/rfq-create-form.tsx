"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "@/i18n/navigation";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Plus, Search, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { useToast } from "@/components/ui/toast";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { usePurchaseRequest } from "@/features/purchase-requests/queries";
import { listSuppliers, type SupplierSummary } from "@/features/suppliers/api";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  QUOTE_CHANNELS,
  channelLabelKey,
  validateCreateRfq,
  type QuoteChannel,
} from "../model";
import { useCreateRfq } from "../queries";

interface SelectedLineState {
  included: boolean;
  quantity: string;
  unitCode: string;
  description: string;
}

interface InvitationRow {
  supplierId: string;
  channel: QuoteChannel;
}

function defaultDeadlineLocal(): string {
  const d = new Date(Date.now() + 7 * 24 * 60 * 60 * 1000);
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

export function RfqCreateForm({
  initialPurchaseRequestId = "",
}: {
  initialPurchaseRequestId?: string;
}) {
  const t = useTranslations("rfqs");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const router = useRouter();
  const { push } = useToast();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const { activeProjectId } = useActiveProject();

  const [prIdInput, setPrIdInput] = useState(initialPurchaseRequestId);
  const [loadedPrId, setLoadedPrId] = useState(initialPurchaseRequestId);
  const [title, setTitle] = useState("");
  const [deadlineAt, setDeadlineAt] = useState(defaultDeadlineLocal);
  const [needByDate, setNeedByDate] = useState("");
  const [instructions, setInstructions] = useState("");
  const [lineOverrides, setLineOverrides] = useState<
    Record<string, Partial<SelectedLineState>>
  >({});
  const [invitations, setInvitations] = useState<InvitationRow[]>([
    { supplierId: "", channel: "email" },
  ]);
  const [formError, setFormError] = useState<string | null>(null);
  const [submitted, setSubmitted] = useState(false);

  const prQuery = usePurchaseRequest(loadedPrId || undefined);
  const createMutation = useCreateRfq();

  const suppliersQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "suppliers", "approved", ""),
    queryFn: ({ signal }) => listSuppliers("approved", undefined, signal),
    enabled: Boolean(tenantId),
    staleTime: 60 * 1000,
  });

  const suppliers: SupplierSummary[] = suppliersQuery.data ?? [];

  const lineSelections = useMemo(() => {
    const pr = prQuery.data;
    if (!pr) return {};
    const next: Record<string, SelectedLineState> = {};
    for (const line of pr.lines) {
      const override = lineOverrides[line.id];
      next[line.id] = {
        included: override?.included ?? true,
        quantity: override?.quantity ?? String(line.quantity),
        unitCode: line.unitCode,
        description: line.itemDescription,
      };
    }
    return next;
  }, [prQuery.data, lineOverrides]);

  const supplierName = (s: SupplierSummary) =>
    locale === "ar" ? s.nameAr ?? s.nameEn ?? s.partyNo : s.nameEn ?? s.nameAr ?? s.partyNo;

  const selectedLinesList = Object.entries(lineSelections)
    .filter(([, state]) => state.included)
    .map(([purchaseRequestLineId, state]) => ({
      purchaseRequestLineId,
      quantity: state.quantity,
      unitCode: state.unitCode,
    }));

  const validation = validateCreateRfq({
    title,
    deadlineAt,
    selectedLines: selectedLinesList,
    invitations,
  });

  const handleLoadPr = () => {
    const trimmed = prIdInput.trim();
    if (!trimmed) return;
    setLoadedPrId(trimmed);
  };

  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setSubmitted(true);
    setFormError(null);

    const pr = prQuery.data;
    const projectId = pr?.projectId ?? activeProjectId;
    if (!pr || !projectId) {
      setFormError(t("validationPrRequired"));
      return;
    }

    if (
      validation.title ||
      validation.deadlineAt ||
      validation.lines ||
      validation.invalidLine ||
      validation.invitations
    ) {
      return;
    }

    const deadlineIso = new Date(deadlineAt).toISOString();

    createMutation.mutate(
      {
        projectId,
        purchaseRequestId: pr.id,
        title: title.trim(),
        deadlineAt: deadlineIso,
        needByDate: needByDate.trim() || null,
        instructions: instructions.trim() || null,
        lines: selectedLinesList.map((line) => ({
          purchaseRequestLineId: line.purchaseRequestLineId,
          quantity: Number(line.quantity),
          unitCode: line.unitCode,
        })),
        invitations: invitations.map((inv) => ({
          supplierId: inv.supplierId,
          channel: inv.channel,
        })),
      },
      {
        onSuccess: (created) => {
          push(t("createdOk"), "ok");
          router.push(`/procurement/rfqs/${created.id}`);
        },
        onError: (err) => setFormError(tErrors(resolveErrorKey(err))),
      },
    );
  };

  return (
    <form onSubmit={handleSubmit} className="space-y-4">
      {formError ? (
        <Card className="flex items-start gap-2 border-s-4 border-danger-700 p-4 text-ui text-danger-900">
          <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden />
          <span role="alert">{formError}</span>
        </Card>
      ) : null}

      <Card className="space-y-4 p-5">
        <Overline>{t("sourcePurchaseRequest")}</Overline>
        <div className="flex flex-wrap items-end gap-3">
          <div className="min-w-[260px] flex-1">
            <Field label={t("purchaseRequestId")} id="rfq-pr-id">
              <Input
                id="rfq-pr-id"
                value={prIdInput}
                onChange={(e) => setPrIdInput(e.target.value)}
                placeholder={t("purchaseRequestIdPlaceholder")}
              />
            </Field>
          </div>
          <Button
            type="button"
            variant="outline"
            onClick={handleLoadPr}
            disabled={!prIdInput.trim() || prQuery.isFetching}
          >
            <Search className="h-4 w-4" aria-hidden />
            {t("loadPurchaseRequest")}
          </Button>
        </div>

        {prQuery.isLoading ? (
          <div className="h-20 animate-pulse rounded-md bg-muted" />
        ) : prQuery.isError ? (
          <EmptyState
            icon={<AlertTriangle className="h-5 w-5" />}
            title={t("prLoadErrorTitle")}
            description={tErrors(resolveErrorKey(prQuery.error))}
          />
        ) : prQuery.data ? (
          <div className="space-y-3 rounded-md border border-border p-4">
            <div className="flex flex-wrap items-center justify-between gap-2 text-ui">
              <span className="font-medium text-foreground">
                {prQuery.data.prNumber ?? prQuery.data.id.slice(0, 8)}
              </span>
              <span className="text-caption text-muted-foreground">
                {t("prLinesCount", { count: prQuery.data.lines.length })}
              </span>
            </div>

            {submitted && (validation.lines || validation.invalidLine) ? (
              <p className="text-caption text-danger-700" role="alert">
                {t(validation.lines ?? validation.invalidLine ?? "validationLines")}
              </p>
            ) : null}

            <div className="space-y-2">
              {prQuery.data.lines.map((line) => {
                const state = lineSelections[line.id];
                if (!state) return null;
                return (
                  <div
                    key={line.id}
                    className="flex flex-wrap items-center gap-3 rounded-md border border-border/60 p-3"
                  >
                    <input
                      type="checkbox"
                      checked={state.included}
                      onChange={(e) =>
                        setLineOverrides((prev) => ({
                          ...prev,
                          [line.id]: { ...prev[line.id], included: e.target.checked },
                        }))
                      }
                      aria-label={line.itemDescription}
                    />
                    <span className="min-w-[180px] flex-1 text-ui text-foreground">
                      {line.itemDescription}
                    </span>
                    <Input
                      className="num h-8 w-28"
                      type="number"
                      step="any"
                      min="0"
                      disabled={!state.included}
                      value={state.quantity}
                      onChange={(e) =>
                        setLineOverrides((prev) => ({
                          ...prev,
                          [line.id]: { ...prev[line.id], quantity: e.target.value },
                        }))
                      }
                      aria-label={t("lineQuantity")}
                    />
                    <span className="w-16 text-caption text-muted-foreground">
                      {state.unitCode}
                    </span>
                  </div>
                );
              })}
            </div>
          </div>
        ) : null}
      </Card>

      <Card className="space-y-4 p-5">
        <Overline>{t("rfqDetailsSection")}</Overline>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field
            label={t("rfqTitle")}
            id="rfq-title"
            error={submitted && validation.title ? t(validation.title) : undefined}
          >
            <Input
              id="rfq-title"
              value={title}
              onChange={(e) => setTitle(e.target.value)}
            />
          </Field>

          <Field
            label={t("deadline")}
            id="rfq-deadline"
            error={submitted && validation.deadlineAt ? t(validation.deadlineAt) : undefined}
          >
            <Input
              id="rfq-deadline"
              type="datetime-local"
              value={deadlineAt}
              onChange={(e) => setDeadlineAt(e.target.value)}
            />
          </Field>

          <Field label={t("needByDate")} id="rfq-need-by">
            <Input
              id="rfq-need-by"
              type="date"
              value={needByDate}
              onChange={(e) => setNeedByDate(e.target.value)}
            />
          </Field>
        </div>

        <Field label={t("instructions")} id="rfq-instructions">
          <Textarea
            id="rfq-instructions"
            rows={3}
            value={instructions}
            onChange={(e) => setInstructions(e.target.value)}
          />
        </Field>
      </Card>

      <Card className="space-y-4 p-5">
        <div className="flex items-center justify-between gap-2">
          <Overline>{t("invitationsSection")}</Overline>
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={() =>
              setInvitations((prev) => [...prev, { supplierId: "", channel: "email" }])
            }
          >
            <Plus className="h-4 w-4" aria-hidden />
            {t("addSupplierRow")}
          </Button>
        </div>

        {submitted && validation.invitations ? (
          <p className="text-caption text-danger-700" role="alert">
            {t(validation.invitations)}
          </p>
        ) : null}

        <div className="space-y-2">
          {invitations.map((row, idx) => (
            <div key={idx} className="flex flex-wrap items-center gap-3">
              <Select
                className="h-9 min-w-[220px] flex-1"
                value={row.supplierId}
                onChange={(e) =>
                  setInvitations((prev) =>
                    prev.map((item, i) =>
                      i === idx ? { ...item, supplierId: e.target.value } : item,
                    ),
                  )
                }
                aria-label={t("supplier")}
              >
                <option value="">{t("selectSupplier")}</option>
                {suppliers.map((s) => (
                  <option key={s.partyId} value={s.partyId}>
                    {supplierName(s)} ({s.partyNo})
                  </option>
                ))}
              </Select>

              <Select
                className="h-9 w-36"
                value={row.channel}
                onChange={(e) =>
                  setInvitations((prev) =>
                    prev.map((item, i) =>
                      i === idx ? { ...item, channel: e.target.value as QuoteChannel } : item,
                    ),
                  )
                }
                aria-label={t("channel")}
              >
                {QUOTE_CHANNELS.map((ch) => (
                  <option key={ch} value={ch}>
                    {t(channelLabelKey(ch))}
                  </option>
                ))}
              </Select>

              {invitations.length > 1 ? (
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  onClick={() =>
                    setInvitations((prev) => prev.filter((_, i) => i !== idx))
                  }
                  aria-label={t("remove")}
                >
                  <Trash2 className="h-4 w-4" aria-hidden />
                </Button>
              ) : null}
            </div>
          ))}
        </div>
      </Card>

      <div className="flex justify-end gap-2">
        <Button type="button" variant="outline" onClick={() => router.push("/procurement/rfqs")}>
          {tCommon("cancel")}
        </Button>
        <Button type="submit" disabled={createMutation.isPending}>
          {createMutation.isPending ? t("saving") : t("createRfqSubmit")}
        </Button>
      </div>
    </form>
  );
}
