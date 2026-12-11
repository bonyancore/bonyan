"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { convertUnit } from "../api";
import { useUnits } from "../queries";

export function UnitsCatalogue() {
  const locale = useLocale();
  const isAr = locale === "ar";
  const t = useTranslations("units");
  const { can } = useAuth();
  const canView = can("core.unit.view");
  const unitsQuery = useUnits();
  const units = unitsQuery.data?.data ?? [];

  const [qty, setQty] = useState("1");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [result, setResult] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);

  async function handleConvert() {
    if (!from || !to) return;
    setLoading(true);
    setError(null);
    setResult(null);
    try {
      const res = await convertUnit({ qty: Number(qty), fromUnitCode: from, toUnitCode: to });
      const data = (res as { data?: { result: number | string; toUnitCode: string } })?.data;
      setResult(data ? `${data.result} ${data.toUnitCode}` : JSON.stringify(res));
    } catch (e: unknown) {
      setError(e instanceof Error ? e.message : "Conversion failed");
    } finally {
      setLoading(false);
    }
  }

  if (!canView) {
    return <div className="p-6 text-sm text-[var(--danger)]">{t("forbidden")}</div>;
  }

  return (
    <div className="space-y-6 p-6">
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      <Card className="p-5">
        <h3 className="mb-3 text-sm font-semibold text-[var(--ink)]">{t("unitConversion")}</h3>
        <div className="flex flex-wrap items-end gap-3">
          <label className="w-28 space-y-1 text-sm">
            <span className="font-medium text-[var(--ink)]">{t("qty")}</span>
            <input value={qty} onChange={(e) => setQty(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
          </label>
          <label className="w-40 space-y-1 text-sm">
            <span className="font-medium text-[var(--ink)]">{t("from")}</span>
            <select value={from} onChange={(e) => setFrom(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
              <option value="">{t("select")}</option>
              {units.map((u) => <option key={u.id} value={u.code}>{u.code}</option>)}
            </select>
          </label>
          <label className="w-40 space-y-1 text-sm">
            <span className="font-medium text-[var(--ink)]">{t("to")}</span>
            <select value={to} onChange={(e) => setTo(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
              <option value="">{t("select")}</option>
              {units.map((u) => <option key={u.id} value={u.code}>{u.code}</option>)}
            </select>
          </label>
          <Button onClick={handleConvert} disabled={loading || !from || !to} className="gap-2">
            <RefreshCw className={`h-4 w-4 ${loading ? "animate-spin" : ""}`} /> {t("convert")}
          </Button>
        </div>
        {result ? <p className="mt-3 text-sm text-[var(--brand)]">{result}</p> : null}
        {error ? <p className="mt-3 text-sm text-[var(--danger)]">{error}</p> : null}
      </Card>

      {unitsQuery.isLoading ? (
        <div className="space-y-3">{Array.from({ length: 4 }).map((_, i) => <Card key={i} className="h-16 animate-pulse" />)}</div>
      ) : (
        <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
          {units.map((u) => (
            <Card key={u.id} className="p-4">
              <div className="flex items-center justify-between">
                <span className="font-mono text-sm font-semibold text-[var(--brand)]">{u.code}</span>
                <Chip>{u.isActive ? t("active") : t("inactive")}</Chip>
              </div>
              <div className="mt-1 text-sm text-[var(--ink)]">{isAr ? u.nameAr : u.nameEn}</div>
              <div className="mt-1 text-xs text-[var(--ink-3)]">{u.dimension} · {u.quantityDecimals} dp</div>
            </Card>
          ))}
        </div>
      )}
    </div>
  );
}