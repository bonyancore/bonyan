"use client";

import { useMemo, useState, type FormEvent } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Plus, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input, Select } from "@/components/ui/field";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { listCostCodes } from "@/features/cost-codes/api";

import { listUnits } from "@/features/units/api";
import { listWorkPackages } from "@/features/work-packages/api";

import { useSuppliers } from "../queries";
import { ApiError } from "@/lib/api/client";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency } from "@/lib/format";
import type { CreatePurchaseOrderBody, PurchaseOrder } from "../api";
import { useCreatePurchaseOrder } from "../queries";
import { todayDateOnly } from "@/features/site-requests/model";

interface DraftLine {
  key: string;
  description: string;
  quantity: string;
  unitCode: string;
  unitPrice: string;
  discountPct: string;
  vatRatePct: string;
  workPackageId: string;
  costCodeId: string;
  neededByDate: string;
}

let lineCounter = 0;
const nextKey = () => `line-${++lineCounter}`;

function emptyLine(neededByDate: string): DraftLine {
  return {
    key: nextKey(),
    description: "",
    quantity: "",
    unitCode: "",
    unitPrice: "",
    discountPct: "0",
    vatRatePct: "0",
    workPackageId: "",
    costCodeId: "",
    neededByDate,
  };
}

export function PurchaseOrderCreateForm({
  projectId,
  currency,
  onCancel,
  onCreated,
}: {
  projectId: string;
  currency: string;
  onCancel: () => void;
  onCreated: (order: PurchaseOrder) => void;
}) {
  const t = useTranslations("purchaseOrders");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;


  const today = todayDateOnly();
  const [supplierId, setSupplierId] = useState("");
  const [origin, setOrigin] = useState("manual");
  const [orderDate, setOrderDate] = useState(today);
  const [currencyCode, setCurrencyCode] = useState(currency || "EGP");
  const [fxRate, setFxRate] = useState("1");
  const [headerDiscount, setHeaderDiscount] = useState("0");
  const [transportAmount, setTransportAmount] = useState("0");
  const [transportVatRate, setTransportVatRate] = useState("0");
  const [otherCharges, setOtherCharges] = useState("0");
  const [paymentTermsCode, setPaymentTermsCode] = useState("");
  const [creditDays, setCreditDays] = useState("0");
  const [lines, setLines] = useState<DraftLine[]>([emptyLine(today)]);
  const [submitError, setSubmitError] = useState<unknown>(null);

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
  const suppliersQuery = useSuppliers();

  const workPackages = workPackagesQuery.data?.data?.items ?? [];
  const costCodes = (costCodesQuery.data?.data ?? []).filter((c: { isPostable: boolean }) => c.isPostable);
  const units = unitsQuery.data?.data ?? [];
  const suppliers = suppliersQuery.data?.data ?? [];

  const isAr = locale === "ar";

  const createMutation = useCreatePurchaseOrder(projectId);

  const updateLine = (key: string, patch: Partial<DraftLine>) => {
    setLines((prev) => prev.map((l) => (l.key === key ? { ...l, ...patch } : l)));
  };

  const draftTotal = useMemo(() => {
    let subtotal = 0;
    for (const l of lines) {
      const qty = Number(l.quantity);
      const price = Number(l.unitPrice);
      const disc = Number(l.discountPct);
      const vat = Number(l.vatRatePct);
      if (!Number.isFinite(qty) || !Number.isFinite(price)) continue;
      const line = qty * price * (1 - (Number.isFinite(disc) ? disc : 0) / 100);
      const vatAmt = line * ((Number.isFinite(vat) ? vat : 0) / 100);
      subtotal += line + vatAmt;
    }
    return subtotal;
  }, [lines]);

  const handleSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setSubmitError(null);

    if (!supplierId) return;
    if (lines.length === 0) return;
    for (const l of lines) {
      if (!l.description.trim() || !l.quantity || !l.unitCode || !l.unitPrice || !l.workPackageId || !l.costCodeId || !l.neededByDate) {
        return;
      }
    }

    const body: CreatePurchaseOrderBody = {
      projectId,
      supplierId,
      origin,
      sourcePurchaseRequestId: null,
      sourceRfqId: null,
      sourceQuoteId: null,
      version: {
        orderDate,
        currency: currencyCode,
        fxRate: Number(fxRate) || 1,
        headerDiscountAmount: Number(headerDiscount) || 0,
        transportAmount: Number(transportAmount) || 0,
        transportVatRatePct: Number(transportVatRate) || 0,
        lines: lines.map((l) => ({
          purchaseRequestLineId: null,
          quoteLineId: null,
          materialId: null,
          description: l.description.trim(),
          quantity: Number(l.quantity),
          unitCode: l.unitCode,
          unitPrice: Number(l.unitPrice),
          discountPct: Number(l.discountPct) || 0,
          vatRatePct: Number(l.vatRatePct) || 0,
          workPackageId: l.workPackageId,
          costCodeId: l.costCodeId,
          neededByDate: l.neededByDate,
          schedule: [{ plannedDate: l.neededByDate, plannedQuantity: Number(l.quantity) }],
          receiptRequired: true,
          leadTimeDays: 0,
        })),
        paymentTermsCode: paymentTermsCode.trim() || null,
        creditDays: Number(creditDays) || 0,
        otherChargesAmount: Number(otherCharges) || 0,
      },
    };

    createMutation.mutate(body, {
      onSuccess: (response) => {
        const created = response.data as PurchaseOrder | undefined;
        if (created) onCreated(created);
      },
      onError: (err) => setSubmitError(err),
    });
  };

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

      <Card className="space-y-4 p-5">
        <div className="grid gap-4 sm:grid-cols-2">
          <Field id="po-supplier" label={t("supplier")} required>
            <Select id="po-supplier" value={supplierId} onChange={(e) => setSupplierId(e.target.value)}>
              <option value="">{t("selectSupplier")}</option>
              {suppliers.map((s: { partyId: string; nameEn: string | null; nameAr: string | null; partyNo: string }) => (
                <option key={s.partyId} value={s.partyId}>
                  {s.partyNo} — {isAr ? s.nameAr : s.nameEn || s.nameAr}
                </option>
              ))}
            </Select>
          </Field>

          <Field id="po-origin" label={t("origin")} required>
            <Select id="po-origin" value={origin} onChange={(e) => setOrigin(e.target.value)}>
              <option value="manual">{t("poOriginManual")}</option>
            </Select>
          </Field>

          <Field id="po-order-date" label={t("orderDate")} required>
            <Input id="po-order-date" type="date" value={orderDate} onChange={(e) => setOrderDate(e.target.value)} />
          </Field>

          <Field id="po-currency" label={t("currency")} required>
            <Input id="po-currency" value={currencyCode} maxLength={3} onChange={(e) => setCurrencyCode(e.target.value.toUpperCase())} />
          </Field>

          <Field id="po-fx" label={t("fxRate")}>
            <Input id="po-fx" type="number" step="any" value={fxRate} onChange={(e) => setFxRate(e.target.value)} />
          </Field>

          <Field id="po-payment-terms" label={t("paymentTerms")}>
            <Input id="po-payment-terms" value={paymentTermsCode} onChange={(e) => setPaymentTermsCode(e.target.value)} />
          </Field>

          <Field id="po-credit-days" label={t("creditDays")}>
            <Input id="po-credit-days" type="number" value={creditDays} onChange={(e) => setCreditDays(e.target.value)} />
          </Field>

          <Field id="po-header-discount" label={t("headerDiscount")}>
            <Input id="po-header-discount" type="number" step="any" value={headerDiscount} onChange={(e) => setHeaderDiscount(e.target.value)} />
          </Field>

          <Field id="po-transport" label={t("transportAmount")}>
            <Input id="po-transport" type="number" step="any" value={transportAmount} onChange={(e) => setTransportAmount(e.target.value)} />
          </Field>

          <Field id="po-transport-vat" label={t("transportVat")}>
            <Input id="po-transport-vat" type="number" step="any" value={transportVatRate} onChange={(e) => setTransportVatRate(e.target.value)} />
          </Field>

          <Field id="po-other-charges" label={t("otherCharges")}>
            <Input id="po-other-charges" type="number" step="any" value={otherCharges} onChange={(e) => setOtherCharges(e.target.value)} />
          </Field>
        </div>
      </Card>

      <Card className="space-y-4 p-5">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <h2 className="text-h2 text-foreground">{t("lineItems")}</h2>
          <Button variant="outline" size="sm" onClick={() => setLines((prev) => [...prev, emptyLine(orderDate)])}>
            <Plus className="h-3.5 w-3.5" />
            {t("addLine")}
          </Button>
        </div>

        <div className="space-y-4">
          {lines.map((line, index) => (
            <Card key={line.key} className="space-y-3 p-4">
              <div className="flex items-center justify-between gap-2">
                <span className="text-caption font-medium text-muted-foreground">{t("line")} {index + 1}</span>
                {lines.length > 1 ? (
                  <Button variant="ghost" size="sm" aria-label={t("removeLine")} onClick={() => setLines((prev) => prev.filter((l) => l.key !== line.key))}>
                    <Trash2 className="h-3.5 w-3.5" />
                  </Button>
                ) : null}
              </div>
              <div className="grid gap-3 sm:grid-cols-2">
                <Field id={`${line.key}-desc`} label={t("description")} required>
                  <Input id={`${line.key}-desc`} value={line.description} onChange={(e) => updateLine(line.key, { description: e.target.value })} />
                </Field>
                <Field id={`${line.key}-wp`} label={t("workPackage")} required>
                  <Select id={`${line.key}-wp`} value={line.workPackageId} onChange={(e) => updateLine(line.key, { workPackageId: e.target.value })}>
                    <option value="">{t("selectWorkPackage")}</option>
                    {workPackages.map((wp: { id: string; code: string; nameAr: string; nameEn: string | null }) => (
                      <option key={wp.id} value={wp.id}>{wp.code} — {isAr ? wp.nameAr : wp.nameEn || wp.nameAr}</option>
                    ))}
                  </Select>
                </Field>
                <Field id={`${line.key}-cc`} label={t("costCode")} required>
                  <Select id={`${line.key}-cc`} value={line.costCodeId} onChange={(e) => updateLine(line.key, { costCodeId: e.target.value })}>
                    <option value="">{t("selectCostCode")}</option>
                    {costCodes.map((cc: { id: string; code: string; nameAr: string; nameEn: string }) => (
                      <option key={cc.id} value={cc.id}>{cc.code} — {isAr ? cc.nameAr : cc.nameEn}</option>
                    ))}
                  </Select>
                </Field>
                <Field id={`${line.key}-unit`} label={t("unit")} required>
                  <Select id={`${line.key}-unit`} value={line.unitCode} onChange={(e) => updateLine(line.key, { unitCode: e.target.value })}>
                    <option value="">{t("unit")}</option>
                    {units.map((u: { code: string; nameAr: string; nameEn: string }) => (
                      <option key={u.code} value={u.code}>{u.code} — {isAr ? u.nameAr : u.nameEn}</option>
                    ))}
                  </Select>
                </Field>
                <Field id={`${line.key}-qty`} label={t("quantity")} required>
                  <Input id={`${line.key}-qty`} type="number" step="any" value={line.quantity} onChange={(e) => updateLine(line.key, { quantity: e.target.value })} />
                </Field>
                <Field id={`${line.key}-price`} label={t("unitPrice")} required>
                  <Input id={`${line.key}-price`} type="number" step="any" value={line.unitPrice} onChange={(e) => updateLine(line.key, { unitPrice: e.target.value })} />
                </Field>
                <Field id={`${line.key}-disc`} label={t("discountPct")}>
                  <Input id={`${line.key}-disc`} type="number" step="any" value={line.discountPct} onChange={(e) => updateLine(line.key, { discountPct: e.target.value })} />
                </Field>
                <Field id={`${line.key}-vat`} label={t("vatRatePct")}>
                  <Input id={`${line.key}-vat`} type="number" step="any" value={line.vatRatePct} onChange={(e) => updateLine(line.key, { vatRatePct: e.target.value })} />
                </Field>
                <Field id={`${line.key}-needed`} label={t("lineNeededBy")} required>
                  <Input id={`${line.key}-needed`} type="date" value={line.neededByDate} onChange={(e) => updateLine(line.key, { neededByDate: e.target.value })} />
                </Field>
              </div>
            </Card>
          ))}
        </div>

        <div className="flex flex-wrap items-center justify-between gap-2 border-t border-border pt-3">
          <span className="text-caption text-muted-foreground">{t("total")}</span>
          <span className="text-h2 text-foreground">{formatCurrency(draftTotal, currencyCode, { locale, numerals })}</span>
        </div>
      </Card>

      {errorText ? (
        <Card className="flex items-start gap-2 border-s-4 border-danger-700 p-4 text-ui text-danger-900">
          <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
          <span role="alert">{errorText}</span>
        </Card>
      ) : null}

      <div className="flex flex-wrap justify-end gap-2">
        <Button variant="outline" onClick={onCancel} disabled={createMutation.isPending}>{t("cancel")}</Button>
        <Button type="submit" disabled={createMutation.isPending || !supplierId}>
          {createMutation.isPending ? t("creating") : t("create")}
        </Button>
      </div>
    </form>
  );
}
