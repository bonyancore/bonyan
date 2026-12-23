"use client";

import { useEffect, useMemo, useState, type FormEvent } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Plus, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { PageHeader } from "@/components/shell/page-header";
import { useToast } from "@/components/ui/toast";
import { useRouter } from "@/i18n/navigation";
import { useAuth } from "@/features/auth/auth-provider";
import { listCostCodes } from "@/features/cost-codes/api";
import { useActiveProject } from "@/features/projects/active-project";
import { listUnits } from "@/features/units/api";
import { listWorkPackages } from "@/features/work-packages/api";
import { resolveErrorKey } from "@/lib/api/errors";
import type { CreatePurchaseRequestBody, UpdatePurchaseRequestBody } from "../api";
import {
  CURRENCY_PATTERN,
  PURCHASE_REQUEST_PRIORITIES,
  validateDraftLine,
  type DraftLine,
  type DraftLineErrorKey,
  type DraftLineField,
  type PurchaseRequestPriority,
} from "../model";
import { useCreatePurchaseRequest, usePurchaseRequest, useUpdatePurchaseRequest } from "../queries";

interface FormLine extends DraftLine {
  key: string;
}

let lineCounter = 0;
const nextKey = () => `line-${++lineCounter}`;

function emptyLine(): FormLine {
  return {
    key: nextKey(),
    workPackageId: "",
    costCodeId: "",
    itemDescription: "",
    quantity: "",
    unitCode: "",
    neededByDate: new Date().toISOString().slice(0, 10),
    estimatedUnitPrice: "",
  };
}

export function PurchaseRequestCreateForm({ requestId }: { requestId?: string } = {}) {
  const isEdit = Boolean(requestId);
  const t = useTranslations("purchaseRequests");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const router = useRouter();
  const { push } = useToast();
  const { user } = useAuth();
  const { activeProject, activeProjectId } = useActiveProject();
  const prQuery = usePurchaseRequest(isEdit ? requestId : undefined);
  const projectId = isEdit
    ? (prQuery.data?.projectId ?? activeProjectId ?? "")
    : (activeProjectId ?? "");

  const createMutation = useCreatePurchaseRequest();
  const updateMutation = useUpdatePurchaseRequest();
  const mutation = isEdit ? updateMutation : createMutation;

  const [currency, setCurrency] = useState(activeProject?.contractCurrency ?? "EGP");
  const [priority, setPriority] = useState<PurchaseRequestPriority>("normal");
  const [notes, setNotes] = useState("");
  const [lines, setLines] = useState<FormLine[]>([emptyLine()]);
  const [lineErrors, setLineErrors] = useState<Record<string, Partial<Record<DraftLineField, DraftLineErrorKey>>>>({});
  const [formErrors, setFormErrors] = useState<{ currency?: string; lines?: string }>({});
  const [actionError, setActionError] = useState<string | null>(null);
  const [initialized, setInitialized] = useState(false);

  useEffect(() => {
    if (!isEdit || initialized || !prQuery.data) return;
    const pr = prQuery.data;
    // eslint-disable-next-line react-hooks/set-state-in-effect
    setCurrency(pr.currency ?? activeProject?.contractCurrency ?? "EGP");
    setPriority((pr.priority === "urgent" ? "urgent" : "normal") as PurchaseRequestPriority);
    setNotes(pr.notes ?? "");
    setLines(
      pr.lines.length > 0
        ? pr.lines.map((line) => ({
            key: nextKey(),
            workPackageId: line.workPackageId ?? "",
            costCodeId: line.costCodeId ?? "",
            itemDescription: line.itemDescription,
            quantity: String(line.quantity),
            unitCode: line.unitCode,
            neededByDate: line.neededByDate ?? new Date().toISOString().slice(0, 10),
            estimatedUnitPrice:
              line.estimatedUnitPrice === null || line.estimatedUnitPrice === undefined
                ? ""
                : String(line.estimatedUnitPrice),
          }))
        : [emptyLine()],
    );
    setInitialized(true);
  }, [isEdit, initialized, prQuery.data, activeProject?.contractCurrency]);

  const workPackagesQuery = useQuery({
    queryKey: ["tenant", user?.tenantId ?? "anonymous", "core", "projects", projectId, "work-packages", "picker"],
    queryFn: ({ signal }) => listWorkPackages({ projectId }, signal),
    enabled: Boolean(projectId),
  });
  const costCodesQuery = useQuery({
    queryKey: ["tenant", user?.tenantId ?? "anonymous", "core", "cost-codes", "picker"],
    queryFn: ({ signal }) => listCostCodes({ isActive: true }, signal),
  });
  const unitsQuery = useQuery({
    queryKey: ["tenant", user?.tenantId ?? "anonymous", "core", "units", "picker"],
    queryFn: ({ signal }) => listUnits({ isActive: true }, signal),
  });

  const isAr = locale === "ar";

  const workPackages = workPackagesQuery.data?.data?.items ?? [];
  const costCodes = useMemo(
    () => (costCodesQuery.data?.data ?? []).filter((code) => code.isPostable),
    [costCodesQuery.data],
  );
  const units = unitsQuery.data?.data ?? [];

  const updateLine = (key: string, patch: Partial<DraftLine>) => {
    setLines((prev) => prev.map((line) => (line.key === key ? { ...line, ...patch } : line)));
  };

  const removeLine = (key: string) => {
    setLines((prev) => (prev.length > 1 ? prev.filter((line) => line.key !== key) : prev));
  };

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setActionError(null);

    const nextFormErrors: { currency?: string; lines?: string } = {};
    if (!CURRENCY_PATTERN.test(currency)) nextFormErrors.currency = t("validationCurrency");
    if (lines.length === 0) nextFormErrors.lines = t("validationLines");

    const nextLineErrors: Record<string, Partial<Record<DraftLineField, DraftLineErrorKey>>> = {};
    for (const line of lines) {
      const result = validateDraftLine(line);
      if (Object.keys(result).length > 0) nextLineErrors[line.key] = result;
    }
    setFormErrors(nextFormErrors);
    setLineErrors(nextLineErrors);
    if (
      nextFormErrors.currency ||
      nextFormErrors.lines ||
      Object.keys(nextLineErrors).length > 0
    ) {
      return;
    }

    const body: CreatePurchaseRequestBody = {
      projectId,
      currency,
      priority,
      notes: notes.trim() ? notes.trim() : null,
      lines: lines.map((line) => ({
        workPackageId: line.workPackageId,
        costCodeId: line.costCodeId,
        materialId: null,
        itemDescription: line.itemDescription.trim(),
        quantity: Number(line.quantity),
        unitCode: line.unitCode,
        neededByDate: line.neededByDate,
        estimatedUnitPrice: line.estimatedUnitPrice.trim() ? Number(line.estimatedUnitPrice) : null,
        zoneId: null,
      })),
    };

    if (isEdit && requestId) {
      updateMutation.mutate(
        { id: requestId, body: body as unknown as UpdatePurchaseRequestBody },
        {
          onSuccess: (updated) => {
            push(t("updatedOk"), "ok");
            router.push(`/procurement/purchase-requests/${updated.id}`);
          },
          onError: (error) => setActionError(tErrors(resolveErrorKey(error))),
        },
      );
    } else {
      createMutation.mutate(body, {
        onSuccess: (created) => {
          push(t("createdOk"), "ok");
          router.push(`/procurement/purchase-requests/${created.id}`);
        },
        onError: (error) => setActionError(tErrors(resolveErrorKey(error))),
      });
    }
  };

  if (!projectId) {
    if (isEdit && prQuery.isLoading) {
      return (
        <div className="space-y-3" role="status" aria-live="polite">
          <Card className="h-24 animate-pulse" />
          <Card className="h-56 animate-pulse" />
        </div>
      );
    }

    if (isEdit && (prQuery.isError || !prQuery.data)) {
      return (
        <EmptyState
          icon={<AlertTriangle className="h-6 w-6" />}
          title={t("emptyTitle")}
          description={t("emptyBody")}
        />
      );
    }

    if (!projectId) {
      return (
        <>
          <PageHeader title={t("title")} subtitle={t("subtitle")} />
          <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
        </>
      );
    }
  }

  return (
    <>
      <PageHeader
        title={isEdit ? t("editTitle") : t("createTitle")}
        subtitle={isEdit ? t("editSubtitle") : t("createSubtitle")}
      />
      <form onSubmit={handleSubmit} className="space-y-4" noValidate>
        {actionError ? (
          <InfoBanner tone="danger">
            <span role="alert">{actionError}</span>
          </InfoBanner>
        ) : null}

        <Card className="grid gap-3 p-4 sm:grid-cols-2">
          <Field id="purchase-request-priority" label={t("priority")}>
            <Select
              id="purchase-request-priority"
              value={priority}
              onChange={(e) => setPriority(e.target.value as PurchaseRequestPriority)}
            >
              {PURCHASE_REQUEST_PRIORITIES.map((value) => (
                <option key={value} value={value}>
                  {value === "urgent" ? t("priorityUrgent") : t("priorityNormal")}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="purchase-request-currency" label={t("currency")} required error={formErrors.currency}>
            <Input
              id="purchase-request-currency"
              value={currency}
              maxLength={3}
              onChange={(e) => setCurrency(e.target.value.toUpperCase())}
            />
          </Field>
          <Field id="purchase-request-notes" label={t("notes")} hint={t("notesHint")} className="sm:col-span-2">
            <Textarea id="purchase-request-notes" value={notes} onChange={(e) => setNotes(e.target.value)} />
          </Field>
        </Card>

        <Card className="space-y-4 p-4">
          <div className="flex items-center justify-between gap-2">
            <h2 className="text-h2 text-foreground">{t("lines")}</h2>
            <Button
              type="button"
              size="sm"
              variant="outline"
              onClick={() => setLines((prev) => [...prev, emptyLine()])}
            >
              <Plus className="h-4 w-4" aria-hidden />
              {t("addLine")}
            </Button>
          </div>
          {lines.map((line, idx) => {
            const errors = lineErrors[line.key] ?? {};
            return (
              <div key={line.key} className="space-y-3 rounded-md border border-border p-3">
                <div className="flex items-center justify-between">
                  <span className="text-caption font-medium text-muted-foreground">
                    {t("line")} {idx + 1}
                  </span>
                  {lines.length > 1 ? (
                    <Button type="button" size="sm" variant="ghost" onClick={() => removeLine(line.key)}>
                      <Trash2 className="h-4 w-4" aria-hidden />
                      {t("removeLine")}
                    </Button>
                  ) : null}
                </div>
                <div className="grid gap-3 sm:grid-cols-2">
                  <Field
                    id={`line-${line.key}-wp`}
                    label={t("workPackage")}
                    required
                    error={errors.workPackageId ? t(errors.workPackageId) : undefined}
                  >
                    <Select
                      id={`line-${line.key}-wp`}
                      value={line.workPackageId}
                      onChange={(e) => updateLine(line.key, { workPackageId: e.target.value })}
                    >
                      <option value="">{t("selectWorkPackage")}</option>
                      {workPackages.map((wp) => (
                        <option key={wp.id} value={wp.id}>
                          {(isAr ? wp.nameAr : wp.nameEn) || wp.code}
                        </option>
                      ))}
                    </Select>
                  </Field>
                  <Field
                    id={`line-${line.key}-cc`}
                    label={t("costCode")}
                    required
                    error={errors.costCodeId ? t(errors.costCodeId) : undefined}
                  >
                    <Select
                      id={`line-${line.key}-cc`}
                      value={line.costCodeId}
                      onChange={(e) => updateLine(line.key, { costCodeId: e.target.value })}
                    >
                      <option value="">{t("selectCostCode")}</option>
                      {costCodes.map((code) => (
                        <option key={code.id} value={code.id}>
                          {code.code} — {(isAr ? code.nameAr : code.nameEn) || code.code}
                        </option>
                      ))}
                    </Select>
                  </Field>
                  <Field
                    id={`line-${line.key}-desc`}
                    label={t("itemDescription")}
                    required
                    error={errors.itemDescription ? t(errors.itemDescription) : undefined}
                    className="sm:col-span-2"
                  >
                    <Input
                      id={`line-${line.key}-desc`}
                      value={line.itemDescription}
                      onChange={(e) => updateLine(line.key, { itemDescription: e.target.value })}
                    />
                  </Field>
                  <Field
                    id={`line-${line.key}-qty`}
                    label={t("quantity")}
                    required
                    error={errors.quantity ? t(errors.quantity) : undefined}
                  >
                    <Input
                      id={`line-${line.key}-qty`}
                      type="number"
                      inputMode="decimal"
                      min="0"
                      step="any"
                      value={line.quantity}
                      onChange={(e) => updateLine(line.key, { quantity: e.target.value })}
                    />
                  </Field>
                  <Field
                    id={`line-${line.key}-unit`}
                    label={t("unit")}
                    required
                    error={errors.unitCode ? t(errors.unitCode) : undefined}
                  >
                    <Select
                      id={`line-${line.key}-unit`}
                      value={line.unitCode}
                      onChange={(e) => updateLine(line.key, { unitCode: e.target.value })}
                    >
                      <option value="">—</option>
                      {units.map((unit) => (
                        <option key={unit.id} value={unit.code}>
                          {unit.code}
                        </option>
                      ))}
                    </Select>
                  </Field>
                  <Field
                    id={`line-${line.key}-date`}
                    label={t("neededBy")}
                    required
                    error={errors.neededByDate ? t(errors.neededByDate) : undefined}
                  >
                    <Input
                      id={`line-${line.key}-date`}
                      type="date"
                      value={line.neededByDate}
                      onChange={(e) => updateLine(line.key, { neededByDate: e.target.value })}
                    />
                  </Field>
                  <Field
                    id={`line-${line.key}-price`}
                    label={t("unitPrice")}
                    hint={t("unitPriceHint")}
                    error={errors.estimatedUnitPrice ? t(errors.estimatedUnitPrice) : undefined}
                  >
                    <Input
                      id={`line-${line.key}-price`}
                      type="number"
                      inputMode="decimal"
                      min="0"
                      step="any"
                      value={line.estimatedUnitPrice}
                      onChange={(e) => updateLine(line.key, { estimatedUnitPrice: e.target.value })}
                    />
                  </Field>
                </div>
              </div>
            );
          })}
          {formErrors.lines ? (
            <p role="alert" className="text-caption text-danger-700">
              {t("validationLines")}
            </p>
          ) : null}
        </Card>

        <div className="flex flex-wrap gap-2">
          <Button type="submit" disabled={mutation.isPending}>
            {mutation.isPending ? (isEdit ? t("saving") : t("creating")) : (isEdit ? t("save") : t("create"))}
          </Button>
          <Button
            type="button"
            variant="outline"
            onClick={() => router.push("/procurement")}
          >
            {t("backToProcurement")}
          </Button>
        </div>
      </form>
    </>
  );
}
