"use client";

import { useMemo, useState } from "react";
import { useForm, useFieldArray } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "@/i18n/navigation";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Plus, Search, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Checkbox, Field, Input, Select, Textarea } from "@/components/ui/field";
import { useToast } from "@/components/ui/toast";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { usePurchaseRequest } from "@/features/purchase-requests/queries";
import { listSuppliers, type SupplierSummary } from "@/features/suppliers/api";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { fieldArrayErrorMessage } from "@/lib/validation/form";
import { createRfqSchema } from "../form-schemas";
import { QUOTE_CHANNELS, channelLabelKey, type QuoteChannel } from "../model";
import { useCreateRfq } from "../queries";

interface SelectedLineState {
  included: boolean;
  quantity: string;
  unitCode: string;
  description: string;
}

function defaultDeadlineLocal(): string {
  const d = new Date(Date.now() + 7 * 24 * 60 * 60 * 1000);
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

export function RfqCreateForm({ initialPurchaseRequestId = "" }: { initialPurchaseRequestId?: string }) {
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
  const [lineOverrides, setLineOverrides] = useState<Record<string, Partial<SelectedLineState>>>({});
  const [formError, setFormError] = useState<string | null>(null);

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

  const handleLoadPr = () => {
    const trimmed = prIdInput.trim();
    if (!trimmed) return;
    setLoadedPrId(trimmed);
  };

  const schema = createRfqSchema(t, {
    hasPurchaseRequest: Boolean(prQuery.data),
    selectedLines: selectedLinesList,
  });

  const {
    register,
    control,
    handleSubmit,
    formState: { errors },
  } = useForm<{
    title: string;
    deadlineAt: string;
    needByDate: string;
    instructions: string;
    invitations: { supplierId: string; channel: QuoteChannel }[];
  }>({
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(schema as any),
    defaultValues: {
      title: "",
      deadlineAt: defaultDeadlineLocal(),
      needByDate: "",
      instructions: "",
      invitations: [{ supplierId: "", channel: "email" }],
    },
  });

  const { fields, append, remove } = useFieldArray({ control, name: "invitations" });

  const linesError = fieldArrayErrorMessage(errors, "lines");
  const invitationsError = fieldArrayErrorMessage(errors, "invitations");

  const submit = async (data: {
    title: string;
    deadlineAt: string;
    needByDate: string;
    instructions: string;
    invitations: { supplierId: string; channel: QuoteChannel }[];
  }) => {
    setFormError(null);
    const pr = prQuery.data;
    const projectId = pr?.projectId ?? activeProjectId;
    if (!pr || !projectId) {
      setFormError(t("validationPrRequired"));
      return;
    }

    const deadlineIso = new Date(data.deadlineAt).toISOString();

    createMutation.mutate(
      {
        projectId,
        purchaseRequestId: pr.id,
        title: data.title.trim(),
        deadlineAt: deadlineIso,
        needByDate: data.needByDate.trim() || null,
        instructions: data.instructions.trim() || null,
        lines: selectedLinesList.map((line) => ({
          purchaseRequestLineId: line.purchaseRequestLineId,
          quantity: Number(line.quantity),
          unitCode: line.unitCode,
        })),
        invitations: data.invitations
          .filter((inv) => inv.supplierId)
          .map((inv) => ({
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
    <form onSubmit={handleSubmit(submit)} className="space-y-4">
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
              <Input id="rfq-pr-id" value={prIdInput} onChange={(e) => setPrIdInput(e.target.value)} placeholder={t("purchaseRequestIdPlaceholder")} />
            </Field>
          </div>
          <Button type="button" variant="outline" onClick={handleLoadPr} disabled={!prIdInput.trim() || prQuery.isFetching}>
            <Search className="h-4 w-4" aria-hidden />
            {t("loadPurchaseRequest")}
          </Button>
        </div>

        {prQuery.isLoading ? (
          <div className="h-20 animate-pulse rounded-md bg-muted" />
        ) : prQuery.isError ? (
          <EmptyState icon={<AlertTriangle className="h-5 w-5" />} title={t("prLoadErrorTitle")} description={tErrors(resolveErrorKey(prQuery.error))} />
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

            {linesError ? (
              <p className="text-caption text-danger-700" role="alert">
                {linesError}
              </p>
            ) : null}

            <div className="space-y-2">
              {prQuery.data.lines.map((line) => {
                const state = lineSelections[line.id];
                if (!state) return null;
                return (
                  <div key={line.id} className="flex flex-wrap items-center gap-3 rounded-md border border-border/60 p-3">
                    <Checkbox
                      checked={state.included}
                      onCheckedChange={(checked) =>
                        setLineOverrides((prev) => ({
                          ...prev,
                          [line.id]: { ...prev[line.id], included: checked },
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
          <Field label={t("rfqTitle")} id="rfq-title" error={errors.title?.message}>
            <Input id="rfq-title" {...register("title")} />
          </Field>

          <Field label={t("deadline")} id="rfq-deadline" error={errors.deadlineAt?.message}>
            <Input id="rfq-deadline" type="datetime-local" {...register("deadlineAt")} />
          </Field>

          <Field label={t("needByDate")} id="rfq-need-by">
            <Input id="rfq-need-by" type="date" {...register("needByDate")} />
          </Field>
        </div>

        <Field label={t("instructions")} id="rfq-instructions">
          <Textarea id="rfq-instructions" rows={3} {...register("instructions")} />
        </Field>
      </Card>

      <Card className="space-y-4 p-5">
        <div className="flex items-center justify-between gap-2">
          <Overline>{t("invitationsSection")}</Overline>
          <Button type="button" variant="outline" size="sm" onClick={() => append({ supplierId: "", channel: "email" })}>
            <Plus className="h-4 w-4" aria-hidden />
            {t("addSupplierRow")}
          </Button>
        </div>

        {invitationsError ? (
          <p className="text-caption text-danger-700" role="alert">
            {invitationsError}
          </p>
        ) : null}

        <div className="space-y-2">
          {fields.map((field, idx) => (
            <div key={field.id} className="flex flex-wrap items-center gap-3">
              <Select className="h-9 min-w-[220px] flex-1" aria-label={t("supplier")} {...register(`invitations.${idx}.supplierId`)}>
                <option value="">{t("selectSupplier")}</option>
                {suppliers.map((s) => (
                  <option key={s.partyId} value={s.partyId}>
                    {supplierName(s)} ({s.partyNo})
                  </option>
                ))}
              </Select>

              <Select className="h-9 w-36" aria-label={t("channel")} {...register(`invitations.${idx}.channel`)}>
                {QUOTE_CHANNELS.map((ch) => (
                  <option key={ch} value={ch}>
                    {t(channelLabelKey(ch))}
                  </option>
                ))}
              </Select>

              {fields.length > 1 ? (
                <Button type="button" variant="ghost" size="sm" onClick={() => remove(idx)} aria-label={t("remove")}>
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
