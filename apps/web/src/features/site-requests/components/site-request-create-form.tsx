"use client";

import { useMemo, useState, type FormEvent } from "react";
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

interface FormErrors {
  workPackageId?: string;
  neededByDate?: string;
  currency?: string;
  lines?: string;
  lineErrors: Record<string, Partial<Record<keyof DraftLine, string>>>;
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
  const [workPackageId, setWorkPackageId] = useState("");
  const [zoneId, setZoneId] = useState("");
  const [requestType, setRequestType] = useState<RequestType>("material");
  const [priority, setPriority] = useState<RequestPriority>("normal");
  const [neededByDate, setNeededByDate] = useState(today);
  const [currencyCode, setCurrencyCode] = useState(currency || "EGP");
  const [notes, setNotes] = useState("");
  const [lines, setLines] = useState<DraftLine[]>([emptyLine(today)]);
  const [errors, setErrors] = useState<FormErrors>({ lineErrors: {} });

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

  const draftTotal = useMemo(
    () =>
      lines.reduce((sum, line) => {
        const qty = Number(line.quantity);
        const price = Number(line.estimatedUnitPrice);
        if (!Number.isFinite(qty) || !Number.isFinite(price)) {
          return sum;
        }
        return sum + qty * price;
      }, 0),
    [lines],
  );

  const updateLine = (key: string, patch: Partial<DraftLine>) => {
    setLines((prev) => prev.map((line) => (line.key === key ? { ...line, ...patch } : line)));
  };

  const validate = (): FormErrors => {
    const next: FormErrors = { lineErrors: {} };

    if (!workPackageId) {
      next.workPackageId = t("validationWorkPackage");
    }
    if (!neededByDate || neededByDate < today) {
      next.neededByDate = t("validationNeededBy");
    }
    if (!CURRENCY_PATTERN.test(currencyCode)) {
      next.currency = t("validationCurrency");
    }
    if (lines.length === 0) {
      next.lines = t("validationLines");
    }

    for (const line of lines) {
      const lineError: Partial<Record<keyof DraftLine, string>> = {};
      if (!line.costCodeId) {
        lineError.costCodeId = t("validationCostCode");
      }
      const qty = Number(line.quantity);
      if (!line.quantity || !Number.isFinite(qty) || qty <= 0) {
        lineError.quantity = t("validationQuantity");
      }
      if (!line.unitCode) {
        lineError.unitCode = t("validationUnit");
      }
      const price = Number(line.estimatedUnitPrice);
      if (line.estimatedUnitPrice === "" || !Number.isFinite(price) || price < 0) {
        lineError.estimatedUnitPrice = t("validationPrice");
      }
      // A material is optional, but then the description carries the line (>= 3 chars).
      if (!line.materialId && line.itemDescription.trim().length < 3) {
        lineError.itemDescription = t("validationItem");
      }
      if (line.neededByDate && neededByDate && line.neededByDate < neededByDate) {
        lineError.neededByDate = t("validationLineDate");
      }
      if (Object.keys(lineError).length > 0) {
        next.lineErrors[line.key] = lineError;
      }
    }

    return next;
  };

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const validation = validate();
    setErrors(validation);
    if (
      validation.workPackageId ||
      validation.neededByDate ||
      validation.currency ||
      validation.lines ||
      Object.keys(validation.lineErrors).length > 0
    ) {
      return;
    }

    const body: CreateSiteRequestBody = {
      projectId,
      workPackageId,
      activityId: null,
      zoneId: zoneId || null,
      clientRequestId: crypto.randomUUID(),
      neededByDate,
      requestType,
      priority,
      currency: currencyCode,
      notes: notes.trim() ? notes.trim() : null,
      lines: lines.map((line) => ({
        costCodeId: line.costCodeId,
        materialId: line.materialId || null,
        itemDescription: line.itemDescription.trim() ? line.itemDescription.trim() : null,
        quantity: Number(line.quantity),
        unitCode: line.unitCode,
        neededByDate: line.neededByDate || neededByDate,
        estimatedUnitPrice: Number(line.estimatedUnitPrice),
      })),
    };

    createMutation.mutate(body, {
      onSuccess: (response) => {
        const created = response.data as SiteRequest | undefined;
        if (created) {
          onCreated(created);
        }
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
    <form onSubmit={handleSubmit} noValidate className="space-y-6">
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
          <Field id="sr-work-package" label={t("workPackage")} required error={errors.workPackageId}>
            <Select
              id="sr-work-package"
              value={workPackageId}
              onChange={(event) => setWorkPackageId(event.target.value)}
              disabled={workPackagesQuery.isLoading}
            >
              <option value="">{t("selectWorkPackage")}</option>
              {workPackages.map((wp) => (
                <option key={wp.id} value={wp.id}>
                  {wp.code} — {isAr ? wp.nameAr : wp.nameEn || wp.nameAr}
                </option>
              ))}
            </Select>
          </Field>

          <Field id="sr-zone" label={t("zone")}>
            <Select id="sr-zone" value={zoneId} onChange={(event) => setZoneId(event.target.value)}>
              <option value="">{t("noZone")}</option>
              {zones.map((zone) => (
                <option key={zone.id} value={zone.id}>
                  {zone.code} — {isAr ? zone.nameAr : zone.nameEn || zone.nameAr}
                </option>
              ))}
            </Select>
          </Field>

          <Field id="sr-type" label={t("requestType")} required>
            <Select
              id="sr-type"
              value={requestType}
              onChange={(event) => setRequestType(event.target.value as RequestType)}
            >
              {REQUEST_TYPES.map((type) => (
                <option key={type} value={type}>
                  {t(typeLabelKey(type))}
                </option>
              ))}
            </Select>
          </Field>

          <Field id="sr-priority" label={t("requestPriority")} required>
            <Select
              id="sr-priority"
              value={priority}
              onChange={(event) => setPriority(event.target.value as RequestPriority)}
            >
              {REQUEST_PRIORITIES.map((value) => (
                <option key={value} value={value}>
                  {t(priorityLabelKey(value))}
                </option>
              ))}
            </Select>
          </Field>

          <Field id="sr-needed-by" label={t("requestNeededBy")} required error={errors.neededByDate}>
            <Input
              id="sr-needed-by"
              type="date"
              min={today}
              value={neededByDate}
              onChange={(event) => setNeededByDate(event.target.value)}
            />
          </Field>

          <Field id="sr-currency" label={t("currency")} required error={errors.currency}>
            <Input
              id="sr-currency"
              value={currencyCode}
              maxLength={3}
              onChange={(event) => setCurrencyCode(event.target.value.toUpperCase())}
            />
          </Field>
        </div>

        <Field id="sr-notes" label={t("notes")} hint={t("notesHint")}>
          <Textarea
            id="sr-notes"
            value={notes}
            maxLength={4000}
            onChange={(event) => setNotes(event.target.value)}
          />
        </Field>
      </Card>

      <Card className="space-y-4 p-5">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 className="text-h2 text-foreground">{t("lineItems")}</h2>
          <Button
            variant="outline"
            size="sm"
            onClick={() => setLines((prev) => [...prev, emptyLine(neededByDate)])}
          >
            <Plus className="h-3.5 w-3.5" />
            {t("addLine")}
          </Button>
        </div>

        {errors.lines ? (
          <p role="alert" className="text-caption text-danger-700">
            {errors.lines}
          </p>
        ) : null}

        <div className="space-y-4">
          {lines.map((line, index) => {
            const lineErrors = errors.lineErrors[line.key] ?? {};
            const lineTotal =
              Number.isFinite(Number(line.quantity)) && Number.isFinite(Number(line.estimatedUnitPrice))
                ? Number(line.quantity) * Number(line.estimatedUnitPrice)
                : 0;
            return (
              <Card key={line.key} className="space-y-3 p-4">
                <div className="flex items-center justify-between gap-2">
                  <span className="text-caption font-medium text-muted-foreground">
                    {t("line")} {index + 1}
                  </span>
                  {lines.length > 1 ? (
                    <Button
                      variant="ghost"
                      size="sm"
                      aria-label={t("removeLine")}
                      onClick={() => setLines((prev) => prev.filter((item) => item.key !== line.key))}
                    >
                      <Trash2 className="h-3.5 w-3.5" />
                    </Button>
                  ) : null}
                </div>

                <div className="grid gap-3 sm:grid-cols-2">
                  <Field id={`${line.key}-cost-code`} label={t("costCode")} required error={lineErrors.costCodeId}>
                    <Select
                      id={`${line.key}-cost-code`}
                      value={line.costCodeId}
                      onChange={(event) => updateLine(line.key, { costCodeId: event.target.value })}
                    >
                      <option value="">{t("selectCostCode")}</option>
                      {costCodes.map((code) => (
                        <option key={code.id} value={code.id}>
                          {code.code} — {isAr ? code.nameAr : code.nameEn}
                        </option>
                      ))}
                    </Select>
                  </Field>

                  <Field id={`${line.key}-material`} label={t("material")}>
                    <Select
                      id={`${line.key}-material`}
                      value={line.materialId}
                      onChange={(event) => updateLine(line.key, { materialId: event.target.value })}
                    >
                      <option value="">{t("freeTextItem")}</option>
                      {materials.map((material) => (
                        <option key={material.id} value={material.id}>
                          {material.code} — {isAr ? material.nameAr : material.nameEn || material.nameAr}
                        </option>
                      ))}
                    </Select>
                  </Field>

                  <Field
                    id={`${line.key}-description`}
                    label={t("itemDescription")}
                    hint={t("itemDescriptionHint")}
                    error={lineErrors.itemDescription}
                  >
                    <Input
                      id={`${line.key}-description`}
                      value={line.itemDescription}
                      maxLength={500}
                      onChange={(event) => updateLine(line.key, { itemDescription: event.target.value })}
                    />
                  </Field>

                  <Field id={`${line.key}-unit`} label={t("unit")} required error={lineErrors.unitCode}>
                    <Select
                      id={`${line.key}-unit`}
                      value={line.unitCode}
                      onChange={(event) => updateLine(line.key, { unitCode: event.target.value })}
                    >
                      <option value="">{t("unit")}</option>
                      {units.map((unit) => (
                        <option key={unit.id} value={unit.code}>
                          {unit.code} — {isAr ? unit.nameAr : unit.nameEn}
                        </option>
                      ))}
                    </Select>
                  </Field>

                  <Field id={`${line.key}-quantity`} label={t("quantity")} required error={lineErrors.quantity}>
                    <Input
                      id={`${line.key}-quantity`}
                      type="number"
                      inputMode="decimal"
                      min="0"
                      step="any"
                      value={line.quantity}
                      onChange={(event) => updateLine(line.key, { quantity: event.target.value })}
                    />
                  </Field>

                  <Field
                    id={`${line.key}-price`}
                    label={t("unitPrice")}
                    required
                    error={lineErrors.estimatedUnitPrice}
                  >
                    <Input
                      id={`${line.key}-price`}
                      type="number"
                      inputMode="decimal"
                      min="0"
                      step="any"
                      value={line.estimatedUnitPrice}
                      onChange={(event) => updateLine(line.key, { estimatedUnitPrice: event.target.value })}
                    />
                  </Field>

                  <Field
                    id={`${line.key}-needed-by`}
                    label={t("lineNeededBy")}
                    required
                    error={lineErrors.neededByDate}
                  >
                    <Input
                      id={`${line.key}-needed-by`}
                      type="date"
                      min={neededByDate || today}
                      value={line.neededByDate}
                      onChange={(event) => updateLine(line.key, { neededByDate: event.target.value })}
                    />
                  </Field>

                  <div className="flex flex-col justify-end">
                    <span className="text-caption text-muted-foreground">{t("lineTotal")}</span>
                    <span className="text-ui font-medium text-foreground">
                      {formatCurrency(lineTotal, currencyCode, { locale, numerals })}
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
            {formatCurrency(draftTotal, currencyCode, { locale, numerals })}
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
