"use client";

import { useState, type FormEvent } from "react";
import { useLocale } from "next-intl";
import { Package, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useCreateWorkPackage, useProjectWorkPackages, useTrades } from "../queries";

export function WorkPackagesManager({ projectId }: { projectId: string }) {
  const locale = useLocale();
  const isAr = locale === "ar";
  const { can } = useAuth();
  const canViewTrades = can("core.trade.view");

  const wpQuery = useProjectWorkPackages(projectId);
  const tradesQuery = useTrades(canViewTrades);
  const createWp = useCreateWorkPackage(projectId);

  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [tradeCode, setTradeCode] = useState("");

  const items = wpQuery.data?.data?.items ?? [];
  const trades = tradesQuery.data?.data ?? [];

  async function handleCreate(e: FormEvent) {
    e.preventDefault();
    if (!nameAr.trim() || !tradeCode) return;
    await createWp.mutateAsync({
      projectId,
      nameAr: nameAr.trim(),
      nameEn: nameEn.trim() || nameAr.trim(),
      tradeId: tradeCode,
      progressMethod: "PHYSICAL",
      isTimeRelated: false,
    });
    setNameAr("");
    setNameEn("");
  }

  return (
    <div className="space-y-6 p-6">
      <PageHeader
        title={isAr ? "حزم العمل" : "Work Packages"}
        subtitle={
          isAr
            ? "إدارة حزم العمل والحِرَف وأكواد التكلفة للمشروع"
            : "Manage project work packages, trades, and cost codes"
        }
      />

      <Card className="p-5">
        <form onSubmit={handleCreate} className="flex flex-wrap items-end gap-3">
          <label className="flex-1 min-w-[180px] space-y-1 text-sm">
            <span className="font-medium text-[var(--ink)]">
              {isAr ? "اسم حزمة العمل (عربي) *" : "Work Package Name (Arabic) *"}
            </span>
            <input
              required
              value={nameAr}
              onChange={(e) => setNameAr(e.target.value)}
              className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3"
            />
          </label>
          <label className="flex-1 min-w-[180px] space-y-1 text-sm">
            <span className="font-medium text-[var(--ink)]">
              {isAr ? "الاسم (إنجليزي)" : "Name (English)"}
            </span>
            <input
              value={nameEn}
              onChange={(e) => setNameEn(e.target.value)}
              className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3"
            />
          </label>
          <label className="w-52 space-y-1 text-sm">
            <span className="font-medium text-[var(--ink)]">
              {isAr ? "الحِرفة *" : "Trade *"}
            </span>
            <select
              required
              value={tradeCode}
              onChange={(e) => setTradeCode(e.target.value)}
              className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3"
            >
              <option value="">{isAr ? "اختر الحِرفة" : "Select trade"}</option>
              {trades.map((t) => (
                <option key={t.code} value={t.code}>
                  {isAr ? t.nameAr : t.nameEn || t.nameAr}
                </option>
              ))}
            </select>
          </label>
          <Button type="submit" disabled={createWp.isPending} className="gap-2">
            <Plus className="h-4 w-4" />
            {isAr ? "إضافة حزمة" : "Add Package"}
          </Button>
        </form>
      </Card>

      {wpQuery.isLoading ? (
        <div className="space-y-3">
          {Array.from({ length: 4 }).map((_, i) => (
            <Card key={i} className="h-16 animate-pulse" />
          ))}
        </div>
      ) : items.length === 0 ? (
        <Card className="p-8 text-center">
          <Package className="mx-auto h-8 w-8 text-[var(--ink-3)]" />
          <p className="mt-2 text-sm text-[var(--ink-2)]">
            {isAr ? "لا توجد حزم عمل مضافة بعد" : "No work packages added yet"}
          </p>
        </Card>
      ) : (
        <div className="space-y-2">
          {items.map((wp) => (
            <Card key={wp.id} className="flex items-center justify-between p-4">
              <div>
                <div className="font-medium text-[var(--ink)]">
                  {isAr ? wp.nameAr : wp.nameEn || wp.nameAr}
                </div>
                <div className="text-xs text-[var(--ink-3)]">
                  {wp.code} · {wp.tradeCode}
                </div>
              </div>
              <Chip>{wp.status}</Chip>
            </Card>
          ))}
        </div>
      )}
    </div>
  );
}
