"use client";

import { useMemo } from "react";
import { useForm, useFieldArray } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useLocale, useTranslations } from "next-intl";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Plus, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { listCostCodes } from "@/features/cost-codes/api";
import { listMaterials } from "@/features/master-data/api";
import { useActiveProject } from "@/features/projects/active-project";
import { listUnits } from "@/features/units/api";
import { listWorkPackages } from "@/features/work-packages/api";
import { useProjectZones } from "@/features/zones/queries";
import { ApiError } from "@/lib/api/client";
import { resolveErrorKey } from "@/lib/api/errors";
import { fieldArrayErrorMessage } from "@/lib/validation/form";
import { formatCurrency } from "@/lib/format";
import {
  REQUEST_PRIORITIES,
  REQUEST_TYPES,
  type CreateSiteRequestBody,
  type RequestPriority,
  type RequestType,
  type SiteRequest,
} from "../api";
import { todayDateOnly } from "../model";
import { useCreateSiteRequest } from "../queries";
import { priorityLabelKey, typeLabelKey } from "../status";

interface DraftLine {
  key: string;
  costCodeId: string;
  materialId: string;
  itemDescription: string;
  quantity: string;
  unitCode: string;
  neededByDate: string;
  estimatedUnitPrice: string;
}

let lineCounter = 0;
const nextKey = () => `line-${++lineCounter}`;

function emptyLine(neededByDate: string): DraftLine {
  return {
    key: nextKey(),
    costCodeId: "",
    materialId: "",
    itemDescription: "",
    quantity: "",
    unitCode: "",
    neededByDate,
    estimatedUnitPrice: "",
  };
}

const CURRENCY_PATTERN = /^[A-Z]{3}$/;

export function SiteRequestCreateForm({
  projectId,
  currency,
  onCancel,
  onCreated,
}: {
  projectId: string;
  currency: string;
  onCancel: () => void;
  onCreated: (request: SiteRequest) => void;
}) {
  const t = useTranslations("siteRequests");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProject } = useActiveProject();

  const today = todayDateOnly();

  const workPackagesQuery = useQuery({
    queryKey: ["tenant", user?.tenantId ?? "anonymous", "core", "projects", projectId, "work-packages", "picker"],
    queryFn: ({ signal }) => listWorkPackages({ projectId }, signal),
    enabled: Boolean(projectId),
  });

  const zonesQuery = useProjectZones(projectId);

  const costCodesQuery = useQuery({
    queryKey: ["tenant", user?.tenantId ?? "anonymous", "core", "cost-codes", "picker"],
    queryFn: ({ signal }) => listCostCodes({ isActive: true }, signal),
  });

  const unitsQuery = useQuery({
    queryKey: ["tenant", user?.tenantId ?? "anonymous", "core", "units", "picker"],
    queryFn: ({ signal }) => listUnits({ isActive: true }, signal),
  });

  const materialsQuery = useQuery({
    queryKey: ["tenant", user?.tenantId ?? "anonymous", "core", "materials", "picker"],
    queryFn: ({ signal }) => listMaterials({ status: "active" }, signal),
  });

  const createMutation = useCreateSiteRequest(projectId);

  const workPackages = workPackagesQuery.data?.data?.items ?? [];
  const zones = zonesQuery.data?.data ?? [];
  const costCodes = useMemo(
    () => (costCodesQuery.data?.data ?? []).filter((code) => code.isPostable),
    [costCodesQuery.data],
  );
  const units = unitsQuery.data?.data ?? [];
  const materials = useMemo(
    () => (materialsQuery.data?.data as Array<{ id: string; code: string; nameAr: string; nameEn: string }> | undefined) ?? [],
    [materialsQuery.data],
  );

  const isAr = locale === "ar";

  const schema = z.object({
    workPackageId: z.string().min(1, t("validationWorkPackage")),
    zoneId: z.string(),
    requestType: z.string(),
    priority: z.string(),
    neededByDate: z.string().min(1, t("validationNeededBy")).refine((v) => v >= today, t("validationNeededBy")),
    currencyCode: z.string().refine((v) => CURRENCY_PATTERN.test(v), t("validationCurrency")),
    notes: z.string(),
    lines: z
      .array(
        z.object({
          key: z.string(),
          costCodeId: z.string().min(1, t("validationCostCode")),
          materialId: z.string(),
          itemDescription: z.string(),
          quantity: z.string().refine((v) => {
            const n = Number(v);
            return v.trim() !== "" && Number.isFinite(n) && n > 0;
          }, t("validationQuantity")),
          unitCode: z.string().min(1, t("validationUnit")),
          neededByDate: z.string(),
          estimatedUnitPrice: z.string().refine((v) => {
            const n = Number(v);
            return v.trim() !== "" && Number.isFinite(n) && n >= 0;
          }, t("validationPrice")),
        }).superRefine((line, ctx) => {
          if (!line.materialId && line.itemDescription.trim().length < 3) {
            ctx.addIssue({ code: z.ZodIssueCode.custom, message: t("validationItem"), path: ["itemDescription"] });
          }
        }),
      )
      .min(1, t("validationLines")),
  }).superRefine((data, ctx) => {
    data.lines.forEach((line, idx) => {
      if (line.neededByDate && data.neededByDate && line.neededByDate < data.neededByDate) {
        ctx.addIssue({ code: z.ZodIssueCode.custom, message: t("validationLineDate"), path: ["lines", idx, "neededByDate"] });
      }
    });
  });

  const {
    register,
    control,
    handleSubmit,
    formState: { errors },
    watch,
    setValue,
  } = useForm<{
    workPackageId: string;
    zoneId: string;
    requestType: string;
    priority: string;
    neededByDate: string;
    currencyCode: string;
    notes: string;
    lines: DraftLine[];
  }>({
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(schema as any),
    defaultValues: {
      workPackageId: "",
      zoneId: "",
      requestType: "material",
      priority: "normal",
      neededByDate: today,
      currencyCode: currency || "EGP",
      notes: "",
      lines: [emptyLine(today)],
    },
  });

  const { fields, append, remove } = useFieldArray({ control, name: "lines" });

  const linesError = fieldArrayErrorMessage(errors, "lines");

  // eslint-disable-next-line react-hooks/incompatible-library
  const watchedLines = watch("lines");
  const watchedNeededByDate = watch("neededByDate");
  const watchedCurrencyCode = watch("currencyCode");

  const draftTotal = useMemo(
    () =>
      (watchedLines ?? []).reduce((sum, line) => {
        const qty = Number(line.quantity);
        const price = Number(line.estimatedUnitPrice);
        if (!Number.isFinite(qty) || !Number.isFinite(price)) return sum;
        return sum + qty * price;
      }, 0),
    [watchedLines],
  );

  const submit = async (data: {
    workPackageId: string;
    zoneId: string;
    requestType: string;
    priority: string;
    neededByDate: string;
    currencyCode: string;
    notes: string;
    lines: DraftLine[];
  }) => {
    const body: CreateSiteRequestBody = {
      projectId,
      workPackageId: data.workPackageId,
      activityId: null,
      zoneId: data.zoneId || null,
      clientRequestId: crypto.randomUUID(),
      neededByDate: data.neededByDate,
      requestType: data.requestType as RequestType,
      priority: data.priority as RequestPriority,
      currency: data.currencyCode,
      notes: data.notes.trim() ? data.notes.trim() : null,
      lines: data.lines.map((line) => ({
        costCodeId: line.costCodeId,
        materialId: line.materialId || null,
        itemDescription: line.itemDescription.trim() ? line.itemDescription.trim() : null,
        quantity: Number(line.quantity),
        unitCode: line.unitCode,
        neededByDate: line.neededByDate || data.neededByDate,
        estimatedUnitPrice: Number(line.estimatedUnitPrice),
      })),
    };

    createMutation.mutate(body, {
      onSuccess: (response) => {
        const created = response.data as SiteRequest | undefined;
        if (created) onCreated(created);
      },
    });
  };

  const submitError = createMutation.error;
  const errorText =
    submitError instanceof ApiError
      ? tErrors(resolveErrorKey(submitError))
      : submitError
        ? tErrors("http.unknown")
        : null;

  return (
    <form onSubmit={handleSubmit(submit)} noValidate className="space-y-6">
      <PageHeader
        title={t("createTitle")}
        subtitle={t("createSubtitle")}
        actions={
          <Button variant="ghost" onClick={onCancel} disabled={createMutation.isPending}>
            {t("cancel")}
          </Button>
        }
      />

      <Card className="space-y-5 p-5">
        <div className="grid gap-4 sm:grid-cols-2">
          <Field id="sr-work-package" label={t("workPackage")} required error={errors.workPackageId?.message}>
            <Select id="sr-work-package" {...register("workPackageId")} disabled={workPackagesQuery.isLoading}>
              <option value="">{t("selectWorkPackage")}</option>
              {workPackages.map((wp) => (
                <option key={wp.id} value={wp.id}>
                  {wp.code} — {isAr ? wp.nameAr : wp.nameEn || wp.nameAr}
                </option>
              ))}
            </Select>
          </Field>

          <Field id="sr-zone" label={t("zone")}>
            <Select id="sr-zone" {...register("zoneId")}>
              <option value="">{t("noZone")}</option>
              {zones.map((zone) => (
                <option key={zone.id} value={zone.id}>
                  {zone.code} — {isAr ? zone.nameAr : zone.nameEn || zone.nameAr}
                </option>
              ))}
            </Select>
          </Field>

          <Field id="sr-type" label={t("requestType")} required>
            <Select id="sr-type" {...register("requestType")}>
              {REQUEST_TYPES.map((type) => (
                <option key={type} value={type}>
                  {t(typeLabelKey(type))}
                </option>
              ))}
            </Select>
          </Field>

          <Field id="sr-priority" label={t("requestPriority")} required>
            <Select id="sr-priority" {...register("priority")}>
              {REQUEST_PRIORITIES.map((value) => (
                <option key={value} value={value}>
                  {t(priorityLabelKey(value))}
                </option>
              ))}
            </Select>
          </Field>

          <Field id="sr-needed-by" label={t("requestNeededBy")} required error={errors.neededByDate?.message}>
            <Input id="sr-needed-by" type="date" min={today} {...register("neededByDate")} />
          </Field>

          <Field id="sr-currency" label={t("currency")} required error={errors.currencyCode?.message}>
            <Input
              id="sr-currency"
              maxLength={3}
              {...register("currencyCode", { onChange: (event) => setValue("currencyCode", event.target.value.toUpperCase()) })}
            />
          </Field>
        </div>

        <Field id="sr-notes" label={t("notes")} hint={t("notesHint")}>
          <Textarea id="sr-notes" maxLength={4000} {...register("notes")} />
        </Field>
      </Card>

      <Card className="space-y-4 p-5">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 className="text-h2 text-foreground">{t("lineItems")}</h2>
          <Button
            variant="outline"
            size="sm"
            type="button"
            onClick={() => append(emptyLine(watchedNeededByDate || today))}
          >
            <Plus className="h-3.5 w-3.5" />
            {t("addLine")}
          </Button>
        </div>

        {linesError ? (
          <p role="alert" className="text-caption text-danger-700">
            {linesError}
          </p>
        ) : null}

        <div className="space-y-4">
          {fields.map((field, index) => {
            const lineErrors = errors.lines?.[index];
            const line = watchedLines?.[index];
            const lineTotal =
              Number.isFinite(Number(line?.quantity)) && Number.isFinite(Number(line?.estimatedUnitPrice))
                ? Number(line.quantity) * Number(line.estimatedUnitPrice)
                : 0;
            return (
              <Card key={field.id} className="space-y-3 p-4">
                <div className="flex items-center justify-between gap-2">
                  <span className="text-caption font-medium text-muted-foreground">
                    {t("line")} {index + 1}
                  </span>
                  {fields.length > 1 ? (
                    <Button
                      variant="ghost"
                      size="sm"
                      type="button"
                      aria-label={t("removeLine")}
                      onClick={() => remove(index)}
                    >
                      <Trash2 className="h-3.5 w-3.5" />
                    </Button>
                  ) : null}
                </div>

                <div className="grid gap-3 sm:grid-cols-2">
                  <Field id={`${field.id}-cost-code`} label={t("costCode")} required error={lineErrors?.costCodeId?.message}>
                    <Select id={`${field.id}-cost-code`} {...register(`lines.${index}.costCodeId`)}>
                      <option value="">{t("selectCostCode")}</option>
                      {costCodes.map((code) => (
                        <option key={code.id} value={code.id}>
                          {code.code} — {isAr ? code.nameAr : code.nameEn}
                        </option>
                      ))}
                    </Select>
                  </Field>

                  <Field id={`${field.id}-material`} label={t("material")}>
                    <Select id={`${field.id}-material`} {...register(`lines.${index}.materialId`)}>
                      <option value="">{t("freeTextItem")}</option>
                      {materials.map((material) => (
                        <option key={material.id} value={material.id}>
                          {material.code} — {isAr ? material.nameAr : material.nameEn || material.nameAr}
                        </option>
                      ))}
                    </Select>
                  </Field>

                  <Field id={`${field.id}-description`} label={t("itemDescription")} hint={t("itemDescriptionHint")} error={lineErrors?.itemDescription?.message}>
                    <Input id={`${field.id}-description`} maxLength={500} {...register(`lines.${index}.itemDescription`)} />
                  </Field>

                  <Field id={`${field.id}-unit`} label={t("unit")} required error={lineErrors?.unitCode?.message}>
                    <Select id={`${field.id}-unit`} {...register(`lines.${index}.unitCode`)}>
                      <option value="">{t("unit")}</option>
                      {units.map((unit) => (
                        <option key={unit.id} value={unit.code}>
                          {unit.code} — {isAr ? unit.nameAr : unit.nameEn}
                        </option>
                      ))}
                    </Select>
                  </Field>

                  <Field id={`${field.id}-quantity`} label={t("quantity")} required error={lineErrors?.quantity?.message}>
                    <Input id={`${field.id}-quantity`} type="number" inputMode="decimal" min="0" step="any" {...register(`lines.${index}.quantity`)} />
                  </Field>

                  <Field id={`${field.id}-price`} label={t("unitPrice")} required error={lineErrors?.estimatedUnitPrice?.message}>
                    <Input id={`${field.id}-price`} type="number" inputMode="decimal" min="0" step="any" {...register(`lines.${index}.estimatedUnitPrice`)} />
                  </Field>

                  <Field id={`${field.id}-needed-by`} label={t("lineNeededBy")} required error={lineErrors?.neededByDate?.message}>
                    <Input id={`${field.id}-needed-by`} type="date" min={watchedNeededByDate || today} {...register(`lines.${index}.neededByDate`)} />
                  </Field>

                  <div className="flex flex-col justify-end">
                    <span className="text-caption text-muted-foreground">{t("lineTotal")}</span>
                    <span className="text-ui font-medium text-foreground">
                      {formatCurrency(lineTotal, watchedCurrencyCode, { locale, numerals })}
                    </span>
                  </div>
                </div>
              </Card>
            );
          })}
        </div>

        <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border pt-3">
          <span className="text-caption text-muted-foreground">{t("total")}</span>
          <span className="text-h2 text-foreground">
            {formatCurrency(draftTotal, watchedCurrencyCode, { locale, numerals })}
          </span>
        </div>
      </Card>

      {errorText ? (
        <Card className="flex items-start gap-2 border-s-4 border-danger-700 p-4 text-ui text-danger-900">
          <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
          <span role="alert">{errorText}</span>
        </Card>
      ) : null}

      {activeProject ? (
        <p className="text-caption text-muted-foreground">
          {activeProject.code} — {isAr ? activeProject.nameAr : activeProject.nameEn || activeProject.nameAr}
        </p>
      ) : null}

      <div className="flex flex-wrap justify-end gap-2">
        <Button variant="outline" onClick={onCancel} disabled={createMutation.isPending}>
          {t("cancel")}
        </Button>
        <Button type="submit" disabled={createMutation.isPending}>
          {createMutation.isPending ? t("creating") : t("create")}
        </Button>
      </div>
    </form>
  );
}
