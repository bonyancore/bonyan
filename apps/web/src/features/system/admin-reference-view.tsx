"use client";

import { useState } from "react";
import { useSearchParams } from "next/navigation";
import { useMutation, useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Plus, RefreshCw, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { useAuth } from "@/features/auth/auth-provider";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  createExchangeRate,
  createHoliday,
  createTaxCode,
  createTrade,
  createUnit,
  deactivateUnit,
  deleteHoliday,
  discardDeadOutboxMessage,
  listAdminUnits,
  listCurrencies,
  listDeadOutboxMessages,
  listExchangeRates,
  listHolidays,
  listNumberSeries,
  listTaxCodes,
  listTrades,
  reactivateUnit,
  replayDeadOutboxMessage,
  updateNumberSeries,
  upsertCurrency,
} from "./admin-api";

type Tab =
  | "currencies"
  | "taxCodes"
  | "exchangeRates"
  | "holidays"
  | "units"
  | "trades"
  | "numberSeries"
  | "failedEvents";

const TABS: readonly Tab[] = [
  "currencies",
  "taxCodes",
  "exchangeRates",
  "holidays",
  "units",
  "trades",
  "numberSeries",
  "failedEvents",
];

export function AdminReferenceView() {
  const t = useTranslations("system");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const { push } = useToast();

  const searchParams = useSearchParams();
  const adminTabParam = searchParams.get("adminTab");
  const [tab, setTab] = useState<Tab>(() =>
    adminTabParam && (TABS as readonly string[]).includes(adminTabParam)
      ? (adminTabParam as Tab)
      : "currencies",
  );
  const [actionError, setActionError] = useState<string | null>(null);

  const [cCode, setCCode] = useState("");
  const [cNameEn, setCNameEn] = useState("");
  const [cNameAr, setCNameAr] = useState("");

  const [tcCode, setTcCode] = useState("");
  const [tcNameEn, setTcNameEn] = useState("");
  const [tcNameAr, setTcNameAr] = useState("");
  const [tcRate, setTcRate] = useState("15");

  const [fxFrom, setFxFrom] = useState("USD");
  const [fxTo, setFxTo] = useState("SAR");
  const [fxRate, setFxRate] = useState("3.75");
  const [fxDate, setFxDate] = useState(() => new Date().toISOString().slice(0, 10));

  const [hDate, setHDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [hNameEn, setHNameEn] = useState("");
  const [hNameAr, setHNameAr] = useState("");

  const [uCode, setUCode] = useState("");
  const [uNameEn, setUNameEn] = useState("");
  const [uNameAr, setUNameAr] = useState("");
  const [uDim, setUDim] = useState("count");

  const [trCode, setTrCode] = useState("");
  const [trNameEn, setTrNameEn] = useState("");
  const [trNameAr, setTrNameAr] = useState("");
  const [trUnit, setTrUnit] = useState("M2");

  const [nsEditCode, setNsEditCode] = useState<string | null>(null);
  const [nsFormat, setNsFormat] = useState("");
  const [nsPadding, setNsPadding] = useState("5");
  const [nsReason, setNsReason] = useState("");

  const [eventAction, setEventAction] = useState<{ id: string; kind: "replay" | "discard" } | null>(null);
  const [eventNote, setEventNote] = useState("");

  const currenciesQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "admin", "currencies"),
    queryFn: ({ signal }) => listCurrencies(signal),
    enabled: Boolean(tenantId && tab === "currencies"),
  });
  const taxCodesQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "admin", "tax-codes"),
    queryFn: ({ signal }) => listTaxCodes(signal),
    enabled: Boolean(tenantId && tab === "taxCodes"),
  });
  const fxQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "admin", "exchange-rates"),
    queryFn: ({ signal }) => listExchangeRates(signal),
    enabled: Boolean(tenantId && tab === "exchangeRates"),
  });
  const holidaysQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "admin", "holidays"),
    queryFn: ({ signal }) => listHolidays(signal),
    enabled: Boolean(tenantId && tab === "holidays"),
  });
  const unitsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "admin", "units"),
    queryFn: ({ signal }) => listAdminUnits(signal),
    enabled: Boolean(tenantId && tab === "units"),
  });
  const tradesQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "admin", "trades"),
    queryFn: ({ signal }) => listTrades(signal),
    enabled: Boolean(tenantId && tab === "trades"),
  });
  const nsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "admin", "number-series"),
    queryFn: ({ signal }) => listNumberSeries(signal),
    enabled: Boolean(tenantId && tab === "numberSeries"),
  });
  const deadQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "admin", "dead-outbox"),
    queryFn: ({ signal }) => listDeadOutboxMessages(signal),
    enabled: Boolean(tenantId && tab === "failedEvents"),
  });

  const onErr = (err: unknown) => setActionError(tErrors(resolveErrorKey(err)));

  const currencyMut = useMutation({
    mutationFn: () =>
      upsertCurrency({
        code: cCode.trim().toUpperCase(),
        nameEn: cNameEn.trim(),
        nameAr: cNameAr.trim() || cNameEn.trim(),
        decimals: 2,
        isEnabled: true,
      }),
    onSuccess: () => { setCCode(""); setCNameEn(""); setCNameAr(""); setActionError(null); push(t("adminSavedOk"), "ok"); void currenciesQuery.refetch(); },
    onError: onErr,
  });

  const taxMut = useMutation({
    mutationFn: () =>
      createTaxCode({
        code: tcCode.trim().toUpperCase(),
        nameEn: tcNameEn.trim(),
        nameAr: tcNameAr.trim() || tcNameEn.trim(),
        taxType: "vat",
        appliesTo: "both",
        isRecoverable: true,
        isDefault: false,
        initialRatePercent: Number(tcRate) || 0,
      }),
    onSuccess: () => { setTcCode(""); setTcNameEn(""); setTcNameAr(""); setActionError(null); push(t("adminSavedOk"), "ok"); void taxCodesQuery.refetch(); },
    onError: onErr,
  });

  const fxMut = useMutation({
    mutationFn: () =>
      createExchangeRate({
        fromCurrency: fxFrom.trim().toUpperCase(),
        toCurrency: fxTo.trim().toUpperCase(),
        rateType: "spot",
        rate: Number(fxRate),
        rateDate: fxDate,
        sourceKind: "manual",
      }),
    onSuccess: () => { setActionError(null); push(t("adminSavedOk"), "ok"); void fxQuery.refetch(); },
    onError: onErr,
  });

  const holidayMut = useMutation({
    mutationFn: () =>
      createHoliday({
        scope: "company",
        holidayDate: hDate,
        kind: "public",
        nameEn: hNameEn.trim(),
        nameAr: hNameAr.trim() || hNameEn.trim(),
      }),
    onSuccess: () => { setHNameEn(""); setHNameAr(""); setActionError(null); push(t("adminSavedOk"), "ok"); void holidaysQuery.refetch(); },
    onError: onErr,
  });

  const delHolidayMut = useMutation({
    mutationFn: (id: string) => deleteHoliday(id),
    onSuccess: () => { setActionError(null); void holidaysQuery.refetch(); },
    onError: onErr,
  });

  const unitMut = useMutation({
    mutationFn: () =>
      createUnit({
        code: uCode.trim().toUpperCase(),
        nameEn: uNameEn.trim(),
        nameAr: uNameAr.trim() || uNameEn.trim(),
        dimension: uDim,
        sortOrder: 0,
        quantityDecimals: 2,
      }),
    onSuccess: () => { setUCode(""); setUNameEn(""); setUNameAr(""); setActionError(null); push(t("adminSavedOk"), "ok"); void unitsQuery.refetch(); },
    onError: onErr,
  });

  const toggleUnitMut = useMutation({
    mutationFn: ({ id, active, rowVersion }: { id: string; active: boolean; rowVersion?: number }) =>
      active
        ? deactivateUnit(id, rowVersion != null ? `"${rowVersion}"` : undefined)
        : reactivateUnit(id, rowVersion != null ? `"${rowVersion}"` : undefined),
    onSuccess: () => { setActionError(null); void unitsQuery.refetch(); },
    onError: onErr,
  });

  const tradeMut = useMutation({
    mutationFn: () =>
      createTrade({
        code: trCode.trim().toUpperCase(),
        nameEn: trNameEn.trim(),
        nameAr: trNameAr.trim() || trNameEn.trim(),
        primaryUnitCode: trUnit.trim().toUpperCase(),
        defaultProgressMethod: "quantity",
        isTimeRelated: false,
        isOptional: false,
      }),
    onSuccess: () => { setTrCode(""); setTrNameEn(""); setTrNameAr(""); setActionError(null); push(t("adminSavedOk"), "ok"); void tradesQuery.refetch(); },
    onError: onErr,
  });

  const nsMut = useMutation({
    mutationFn: () =>
      updateNumberSeries(nsEditCode!, {
        format: nsFormat.trim() || null,
        padding: nsPadding ? Number(nsPadding) : null,
        startAt: null,
        reason: nsReason.trim() || null,
      }),
    onSuccess: () => { setNsEditCode(null); setNsReason(""); setActionError(null); push(t("adminSavedOk"), "ok"); void nsQuery.refetch(); },
    onError: onErr,
  });

  const eventMut = useMutation({
    mutationFn: () =>
      eventAction!.kind === "replay"
        ? replayDeadOutboxMessage(eventAction!.id, eventNote.trim())
        : discardDeadOutboxMessage(eventAction!.id, eventNote.trim()),
    onSuccess: () => { setEventAction(null); setEventNote(""); setActionError(null); push(t("adminSavedOk"), "ok"); void deadQuery.refetch(); },
    onError: onErr,
  });

  const tabLabel = (item: Tab) => {
    switch (item) {
      case "currencies": return t("adminCurrencies");
      case "taxCodes": return t("adminTaxCodes");
      case "exchangeRates": return t("adminExchangeRates");
      case "holidays": return t("adminHolidays");
      case "units": return t("adminUnits");
      case "trades": return t("adminTrades");
      case "numberSeries": return t("adminNumberSeries");
      case "failedEvents": return t("adminFailedEvents");
    }
  };

  return (
    <Card className="mt-6 space-y-4 p-5">
      <Overline>{t("adminConsoleTitle")}</Overline>
      <div className="flex flex-wrap gap-1.5 border-b border-border pb-3">
        {TABS.map((item) => (
          <button
            key={item}
            type="button"
            onClick={() => { setTab(item); setActionError(null); }}
            className={`rounded-md border px-2.5 py-1 text-caption font-medium ${tab === item ? "border-ink-900 bg-ink-900 text-white" : "border-border bg-card text-muted-foreground hover:bg-hover hover:text-foreground"}`}
          >
            {tabLabel(item)}
          </button>
        ))}
      </div>

      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

      {tab === "currencies" ? (
        <div className="space-y-3">
          <div className="flex flex-wrap items-end gap-2">
            <Field id="adm-cur-code" label={t("adminCode")}><Input id="adm-cur-code" dir="ltr" className="w-24" value={cCode} onChange={(e) => setCCode(e.target.value)} /></Field>
            <Field id="adm-cur-en" label={t("adminNameEn")}><Input id="adm-cur-en" value={cNameEn} onChange={(e) => setCNameEn(e.target.value)} /></Field>
            <Field id="adm-cur-ar" label={t("adminNameAr")}><Input id="adm-cur-ar" value={cNameAr} onChange={(e) => setCNameAr(e.target.value)} /></Field>
            <Button size="sm" disabled={!cCode.trim() || !cNameEn.trim() || currencyMut.isPending} onClick={() => currencyMut.mutate()}><Plus className="size-3.5" aria-hidden />{tCommon("save")}</Button>
          </div>
          <ul className="divide-y text-ui">
            {(currenciesQuery.data ?? []).map((c) => (
              <li key={c.code} className="flex items-center justify-between py-2">
                <span><span className="num font-medium">{c.code}</span> — {locale === "ar" ? c.nameAr : c.nameEn}</span>
                <StatusChip tone={c.isEnabled ? "ok" : "neutral"}>{c.isEnabled ? "enabled" : "disabled"}</StatusChip>
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      {tab === "taxCodes" ? (
        <div className="space-y-3">
          <div className="flex flex-wrap items-end gap-2">
            <Field id="adm-tc-code" label={t("adminCode")}><Input id="adm-tc-code" dir="ltr" className="w-24" value={tcCode} onChange={(e) => setTcCode(e.target.value)} /></Field>
            <Field id="adm-tc-en" label={t("adminNameEn")}><Input id="adm-tc-en" value={tcNameEn} onChange={(e) => setTcNameEn(e.target.value)} /></Field>
            <Field id="adm-tc-ar" label={t("adminNameAr")}><Input id="adm-tc-ar" value={tcNameAr} onChange={(e) => setTcNameAr(e.target.value)} /></Field>
            <Field id="adm-tc-rate" label="%"><Input id="adm-tc-rate" type="number" className="num w-20" value={tcRate} onChange={(e) => setTcRate(e.target.value)} /></Field>
            <Button size="sm" disabled={!tcCode.trim() || !tcNameEn.trim() || taxMut.isPending} onClick={() => taxMut.mutate()}><Plus className="size-3.5" aria-hidden />{tCommon("save")}</Button>
          </div>
          <ul className="divide-y text-ui">
            {(taxCodesQuery.data ?? []).map((tc) => (
              <li key={tc.id} className="flex items-center justify-between py-2">
                <span><span className="num font-medium">{tc.code}</span> — {locale === "ar" ? tc.nameAr : tc.nameEn}</span>
                <span className="text-caption text-muted-foreground">{tc.taxType} · {tc.appliesTo}</span>
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      {tab === "exchangeRates" ? (
        <div className="space-y-3">
          <div className="flex flex-wrap items-end gap-2">
            <Field id="adm-fx-from" label="From"><Input id="adm-fx-from" dir="ltr" className="w-20" value={fxFrom} onChange={(e) => setFxFrom(e.target.value)} /></Field>
            <Field id="adm-fx-to" label="To"><Input id="adm-fx-to" dir="ltr" className="w-20" value={fxTo} onChange={(e) => setFxTo(e.target.value)} /></Field>
            <Field id="adm-fx-rate" label="Rate"><Input id="adm-fx-rate" type="number" step="any" className="num w-24" value={fxRate} onChange={(e) => setFxRate(e.target.value)} /></Field>
            <Field id="adm-fx-date" label="Date"><Input id="adm-fx-date" type="date" value={fxDate} onChange={(e) => setFxDate(e.target.value)} /></Field>
            <Button size="sm" disabled={!fxFrom.trim() || !fxTo.trim() || !(Number(fxRate) > 0) || fxMut.isPending} onClick={() => fxMut.mutate()}><Plus className="size-3.5" aria-hidden />{tCommon("save")}</Button>
          </div>
          <ul className="divide-y text-ui">
            {(fxQuery.data ?? []).map((r) => (
              <li key={r.id} className="flex items-center justify-between py-2">
                <span className="num">{r.fromCurrency} → {r.toCurrency} = {r.rate}</span>
                <span className="num text-caption text-muted-foreground">{r.rateDate}</span>
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      {tab === "holidays" ? (
        <div className="space-y-3">
          <div className="flex flex-wrap items-end gap-2">
            <Field id="adm-hol-date" label="Date"><Input id="adm-hol-date" type="date" value={hDate} onChange={(e) => setHDate(e.target.value)} /></Field>
            <Field id="adm-hol-en" label={t("adminNameEn")}><Input id="adm-hol-en" value={hNameEn} onChange={(e) => setHNameEn(e.target.value)} /></Field>
            <Field id="adm-hol-ar" label={t("adminNameAr")}><Input id="adm-hol-ar" value={hNameAr} onChange={(e) => setHNameAr(e.target.value)} /></Field>
            <Button size="sm" disabled={!hDate || !hNameEn.trim() || holidayMut.isPending} onClick={() => holidayMut.mutate()}><Plus className="size-3.5" aria-hidden />{tCommon("save")}</Button>
          </div>
          <ul className="divide-y text-ui">
            {(holidaysQuery.data ?? []).map((h) => (
              <li key={h.id} className="flex items-center justify-between py-2">
                <span><span className="num font-medium">{h.holidayDate}</span> — {locale === "ar" ? h.nameAr : h.nameEn}</span>
                <Button size="sm" variant="ghost" onClick={() => delHolidayMut.mutate(h.id)}><Trash2 className="size-3.5" aria-hidden /></Button>
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      {tab === "units" ? (
        <div className="space-y-3">
          <div className="flex flex-wrap items-end gap-2">
            <Field id="adm-u-code" label={t("adminCode")}><Input id="adm-u-code" dir="ltr" className="w-24" value={uCode} onChange={(e) => setUCode(e.target.value)} /></Field>
            <Field id="adm-u-en" label={t("adminNameEn")}><Input id="adm-u-en" value={uNameEn} onChange={(e) => setUNameEn(e.target.value)} /></Field>
            <Field id="adm-u-ar" label={t("adminNameAr")}><Input id="adm-u-ar" value={uNameAr} onChange={(e) => setUNameAr(e.target.value)} /></Field>
            <Field id="adm-u-dim" label="Dim">
              <Select id="adm-u-dim" value={uDim} onChange={(e) => setUDim(e.target.value)}>
                <option value="count">count</option>
                <option value="length">length</option>
                <option value="area">area</option>
                <option value="volume">volume</option>
                <option value="mass">mass</option>
              </Select>
            </Field>
            <Button size="sm" disabled={!uCode.trim() || !uNameEn.trim() || unitMut.isPending} onClick={() => unitMut.mutate()}><Plus className="size-3.5" aria-hidden />{tCommon("save")}</Button>
          </div>
          <ul className="divide-y text-ui">
            {(unitsQuery.data ?? []).map((u) => (
              <li key={u.id} className="flex items-center justify-between py-2">
                <span><span className="num font-medium">{u.code}</span> — {locale === "ar" ? u.nameAr : u.nameEn}</span>
                <Button size="sm" variant="ghost" onClick={() => toggleUnitMut.mutate({ id: u.id, active: u.isActive !== false, rowVersion: u.rowVersion })}>
                  {u.isActive === false ? "activate" : "deactivate"}
                </Button>
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      {tab === "trades" ? (
        <div className="space-y-3">
          <div className="flex flex-wrap items-end gap-2">
            <Field id="adm-tr-code" label={t("adminCode")}><Input id="adm-tr-code" dir="ltr" className="w-24" value={trCode} onChange={(e) => setTrCode(e.target.value)} /></Field>
            <Field id="adm-tr-en" label={t("adminNameEn")}><Input id="adm-tr-en" value={trNameEn} onChange={(e) => setTrNameEn(e.target.value)} /></Field>
            <Field id="adm-tr-ar" label={t("adminNameAr")}><Input id="adm-tr-ar" value={trNameAr} onChange={(e) => setTrNameAr(e.target.value)} /></Field>
            <Field id="adm-tr-unit" label="Unit"><Input id="adm-tr-unit" dir="ltr" className="w-20" value={trUnit} onChange={(e) => setTrUnit(e.target.value)} /></Field>
            <Button size="sm" disabled={!trCode.trim() || !trNameEn.trim() || tradeMut.isPending} onClick={() => tradeMut.mutate()}><Plus className="size-3.5" aria-hidden />{tCommon("save")}</Button>
          </div>
          <ul className="divide-y text-ui">
            {(tradesQuery.data ?? []).map((tr) => (
              <li key={tr.id} className="flex items-center justify-between py-2">
                <span><span className="num font-medium">{tr.code}</span> — {locale === "ar" ? tr.nameAr : tr.nameEn}</span>
                <span className="text-caption text-muted-foreground">{tr.primaryUnitCode}</span>
              </li>
            ))}
          </ul>
        </div>
      ) : null}

      {tab === "numberSeries" ? (
        <ul className="divide-y text-ui">
          {(nsQuery.data ?? []).map((ns) => (
            <li key={ns.code} className="flex flex-wrap items-center justify-between gap-2 py-2">
              <span>
                <span className="num font-medium">{ns.code}</span>
                {ns.format ? <span className="ms-2 font-mono text-caption text-muted-foreground">{ns.format}</span> : null}
              </span>
              <Button size="sm" variant="outline" onClick={() => { setNsFormat(ns.format ?? ""); setNsPadding(String(ns.padding ?? 5)); setNsReason(""); setNsEditCode(ns.code); }}>
                {tCommon("edit")}
              </Button>
            </li>
          ))}
        </ul>
      ) : null}

      {tab === "failedEvents" ? (
        <ul className="divide-y text-ui">
          {(deadQuery.data ?? []).length === 0 ? (
            <p className="text-caption text-muted-foreground">{t("adminNoFailedEvents")}</p>
          ) : (deadQuery.data ?? []).map((ev) => (
            <li key={ev.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
              <div>
                <div className="font-medium text-foreground">{ev.eventType ?? ev.id.slice(0, 8)}</div>
                {ev.error ? <div className="text-caption text-danger-900">{ev.error}</div> : null}
              </div>
              <div className="flex gap-2">
                <Button size="sm" variant="outline" onClick={() => { setEventNote(""); setEventAction({ id: ev.id, kind: "replay" }); }}>
                  <RefreshCw className="size-3.5" aria-hidden />{t("adminReplay")}
                </Button>
                <Button size="sm" variant="ghost" onClick={() => { setEventNote(""); setEventAction({ id: ev.id, kind: "discard" }); }}>
                  {t("adminDiscard")}
                </Button>
              </div>
            </li>
          ))}
        </ul>
      ) : null}

      <ConfirmDialog
        open={Boolean(nsEditCode)}
        onOpenChange={(open) => !open && setNsEditCode(null)}
        title={nsEditCode ?? ""}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={nsMut.isPending}
        onConfirm={() => nsMut.mutate()}
      >
        <div className="space-y-3">
          <Field id="adm-ns-fmt" label={t("adminFormat")}><Input id="adm-ns-fmt" dir="ltr" value={nsFormat} onChange={(e) => setNsFormat(e.target.value)} /></Field>
          <Field id="adm-ns-pad" label={t("adminPadding")}><Input id="adm-ns-pad" type="number" className="num" value={nsPadding} onChange={(e) => setNsPadding(e.target.value)} /></Field>
          <Field id="adm-ns-reason" label={t("adminReason")}><Input id="adm-ns-reason" value={nsReason} onChange={(e) => setNsReason(e.target.value)} /></Field>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={Boolean(eventAction)}
        onOpenChange={(open) => !open && setEventAction(null)}
        title={eventAction?.kind === "replay" ? t("adminReplay") : t("adminDiscard")}
        confirmLabel={eventAction?.kind === "replay" ? t("adminReplay") : t("adminDiscard")}
        cancelLabel={tCommon("cancel")}
        loading={eventMut.isPending}
        disabled={!eventNote.trim()}
        onConfirm={() => eventMut.mutate()}
      >
        <Field id="adm-ev-note" label={t("adminReason")} required>
          <Input id="adm-ev-note" value={eventNote} onChange={(e) => setEventNote(e.target.value)} />
        </Field>
      </ConfirmDialog>
    </Card>
  );
}
