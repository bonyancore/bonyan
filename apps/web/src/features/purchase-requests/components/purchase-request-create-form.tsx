"use client";

import { useMemo } from "react";
import { useForm, useFieldArray } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useLocale, useTranslations } from "next-intl";
import { useQuery } from "@tanstack/react-query";
import { Plus, Trash2 } from "lucide-react";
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
import { fieldArrayErrorMessage } from "@/lib/validation/form";
import type { CreatePurchaseRequestBody } from "../api";
import {
  CURRENCY_PATTERN,
  PURCHASE_REQUEST_PRIORITIES,
  type DraftLine,
  type PurchaseRequestPriority,
} from "../model";
import { useCreatePurchaseRequest } from "../queries";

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

export function PurchaseRequestCreateForm() {
  const t = useTranslations("purchaseRequests");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const router = useRouter();
  const { push } = useToast();
  const { user } = useAuth();
  const { activeProject, activeProjectId } = useActiveProject();
  const projectId = activeProjectId ?? "";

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

  const createMutation = useCreatePurchaseRequest();
  const isAr = locale === "ar";

  const workPackages = workPackagesQuery.data?.data?.items ?? [];
  const costCodes = useMemo(
    () => (costCodesQuery.data?.data ?? []).filter((code) => code.isPostable),
    [costCodesQuery.data],
  );
  const units = unitsQuery.data?.data ?? [];

  const schema = z.object({
    currency: z.string().refine((v) => CURRENCY_PATTERN.test(v), t("validationCurrency")),
    priority: z.string(),
    notes: z.string(),
    lines: z
      .array(
        z.object({
          key: z.string(),
          workPackageId: z.string().min(1, t("validationWorkPackage")),
          costCodeId: z.string().min(1, t("validationCostCode")),
          itemDescription: z.string().refine((v) => v.trim().length >= 3, t("validationItem")),
          quantity: z.string().refine((v) => {
            const n = Number(v);
            return v.trim() !== "" && Number.isFinite(n) && n > 0;
          }, t("validationQuantity")),
          unitCode: z.string().min(1, t("validationUnit")),
          neededByDate: z.string().refine(
            (value) => /^\d{4}-\d{2}-\d{2}$/.test(value) && !Number.isNaN(Date.parse(value)),
            t("validationNeededBy"),
          ),
          estimatedUnitPrice: z.string().refine((v) => {
            if (v.trim() === "") return true;
            const n = Number(v);
            return Number.isFinite(n) && n >= 0;
          }, t("validationPrice")),
        }),
      )
      .min(1, t("validationLines")),
  });

  const {
    register,
    control,
    handleSubmit,
    formState: { errors },
    setValue,
  } = useForm<{
    currency: string;
    priority: string;
    notes: string;
    lines: FormLine[];
  }>({
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(schema as any),
    defaultValues: {
      currency: activeProject?.contractCurrency ?? "EGP",
      priority: "normal",
      notes: "",
      lines: [emptyLine()],
    },
  });

  const { fields, append, remove } = useFieldArray({ control, name: "lines" });

  const linesError = fieldArrayErrorMessage(errors, "lines");

  const submit = async (data: {
    currency: string;
    priority: string;
    notes: string;
    lines: FormLine[];
  }) => {
    const body: CreatePurchaseRequestBody = {
      projectId,
      currency: data.currency,
      priority: data.priority as PurchaseRequestPriority,
      notes: data.notes.trim() ? data.notes.trim() : null,
      lines: data.lines.map((line) => ({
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

    createMutation.mutate(body, {
      onSuccess: (created) => {
        push(t("createdOk"), "ok");
        router.push(`/procurement/purchase-requests/${created.id}`);
      },
    });
  };

  if (!projectId) {
    return (
      <>
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      </>
    );
  }

  const actionError = createMutation.error
    ? tErrors(resolveErrorKey(createMutation.error))
    : null;

  return (
    <>
      <PageHeader title={t("createTitle")} subtitle={t("createSubtitle")} />
      <form onSubmit={handleSubmit(submit)} className="space-y-4" noValidate>
        {actionError ? (
          <InfoBanner tone="danger">
            <span role="alert">{actionError}</span>
          </InfoBanner>
        ) : null}

        <Card className="grid gap-3 p-4 sm:grid-cols-2">
          <Field id="purchase-request-priority" label={t("priority")}>
            <Select id="purchase-request-priority" {...register("priority")}>
              {PURCHASE_REQUEST_PRIORITIES.map((value) => (
                <option key={value} value={value}>
                  {value === "urgent" ? t("priorityUrgent") : t("priorityNormal")}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="purchase-request-currency" label={t("currency")} required error={errors.currency?.message}>
            <Input
              id="purchase-request-currency"
              maxLength={3}
              {...register("currency", { onChange: (e) => setValue("currency", e.target.value.toUpperCase()) })}
            />
          </Field>
          <Field id="purchase-request-notes" label={t("notes")} hint={t("notesHint")} className="sm:col-span-2">
            <Textarea id="purchase-request-notes" {...register("notes")} />
          </Field>
        </Card>

        <Card className="space-y-4 p-4">
          <div className="flex items-center justify-between gap-2">
            <h2 className="text-h2 text-foreground">{t("lines")}</h2>
            <Button type="button" size="sm" variant="outline" onClick={() => append(emptyLine())}>
              <Plus className="h-4 w-4" aria-hidden />
              {t("addLine")}
            </Button>
          </div>
          {fields.map((field, idx) => {
            const lineErrors = errors.lines?.[idx];
            return (
              <div key={field.id} className="space-y-3 rounded-md border border-border p-3">
                <div className="flex items-center justify-between">
                  <span className="text-caption font-medium text-muted-foreground">
                    {t("line")} {idx + 1}
                  </span>
                  {fields.length > 1 ? (
                    <Button type="button" size="sm" variant="ghost" onClick={() => remove(idx)}>
                      <Trash2 className="h-4 w-4" aria-hidden />
                      {t("removeLine")}
                    </Button>
                  ) : null}
                </div>
                <div className="grid gap-3 sm:grid-cols-2">
                  <Field id={`line-${field.id}-wp`} label={t("workPackage")} required error={lineErrors?.workPackageId?.message}>
                    <Select id={`line-${field.id}-wp`} {...register(`lines.${idx}.workPackageId`)}>
                      <option value="">{t("selectWorkPackage")}</option>
                      {workPackages.map((wp) => (
                        <option key={wp.id} value={wp.id}>
                          {(isAr ? wp.nameAr : wp.nameEn) || wp.code}
                        </option>
                      ))}
                    </Select>
                  </Field>
                  <Field id={`line-${field.id}-cc`} label={t("costCode")} required error={lineErrors?.costCodeId?.message}>
                    <Select id={`line-${field.id}-cc`} {...register(`lines.${idx}.costCodeId`)}>
                      <option value="">{t("selectCostCode")}</option>
                      {costCodes.map((code) => (
                        <option key={code.id} value={code.id}>
                          {code.code} — {(isAr ? code.nameAr : code.nameEn) || code.code}
                        </option>
                      ))}
                    </Select>
                  </Field>
                  <Field id={`line-${field.id}-desc`} label={t("itemDescription")} required error={lineErrors?.itemDescription?.message} className="sm:col-span-2">
                    <Input id={`line-${field.id}-desc`} {...register(`lines.${idx}.itemDescription`)} />
                  </Field>
                  <Field id={`line-${field.id}-qty`} label={t("quantity")} required error={lineErrors?.quantity?.message}>
                    <Input id={`line-${field.id}-qty`} type="number" inputMode="decimal" min="0" step="any" {...register(`lines.${idx}.quantity`)} />
                  </Field>
                  <Field id={`line-${field.id}-unit`} label={t("unit")} required error={lineErrors?.unitCode?.message}>
                    <Select id={`line-${field.id}-unit`} {...register(`lines.${idx}.unitCode`)}>
                      <option value="">—</option>
                      {units.map((unit) => (
                        <option key={unit.id} value={unit.code}>
                          {unit.code}
                        </option>
                      ))}
                    </Select>
                  </Field>
                  <Field id={`line-${field.id}-date`} label={t("neededBy")} required error={lineErrors?.neededByDate?.message}>
                    <Input id={`line-${field.id}-date`} type="date" {...register(`lines.${idx}.neededByDate`)} />
                  </Field>
                  <Field id={`line-${field.id}-price`} label={t("unitPrice")} hint={t("unitPriceHint")} error={lineErrors?.estimatedUnitPrice?.message}>
                    <Input id={`line-${field.id}-price`} type="number" inputMode="decimal" min="0" step="any" {...register(`lines.${idx}.estimatedUnitPrice`)} />
                  </Field>
                </div>
              </div>
            );
          })}
          {linesError ? (
            <p role="alert" className="text-caption text-danger-700">
              {linesError}
            </p>
          ) : null}
        </Card>

        <div className="flex flex-wrap gap-2">
          <Button type="submit" disabled={createMutation.isPending}>
            {createMutation.isPending ? t("creating") : t("create")}
          </Button>
          <Button type="button" variant="outline" onClick={() => router.push("/procurement")}>
            {t("backToProcurement")}
          </Button>
        </div>
      </form>
    </>
  );
}
