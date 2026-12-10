"use client";

import { useState, type FormEvent } from "react";
import { useLocale } from "next-intl";
import { Layers, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { PageHeader } from "@/components/shell/page-header";
import { useCreateZone, useProjectZones } from "../queries";

export function ZonesManager({ projectId }: { projectId: string }) {
  const locale = useLocale();
  const isAr = locale === "ar";
  const zonesQuery = useProjectZones(projectId);
  const createZone = useCreateZone(projectId);

  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [zoneType, setZoneType] = useState("building");

  const zones = zonesQuery.data?.data ?? [];

  async function handleCreate(e: FormEvent) {
    e.preventDefault();
    if (!nameAr.trim()) return;
    await createZone.mutateAsync({
      projectId,
      code: `Z-${Date.now().toString(36).toUpperCase()}`,
      sortOrder: zones.length + 1,
      nameAr: nameAr.trim(),
      nameEn: nameEn.trim() || null,
      zoneType,
    });
    setNameAr("");
    setNameEn("");
  }

  return (
    <div className="space-y-6 p-6">
      <PageHeader
        title={isAr ? "النطاقات والمناطق" : "Zones & Floors"}
        subtitle={
          isAr
            ? "إدارة الهيكل الهرمي للمناطق والمباني والطوابق"
            : "Manage hierarchical zones, buildings, and floors"
        }
      />

      <Card className="p-5">
        <form onSubmit={handleCreate} className="flex flex-wrap items-end gap-3">
          <label className="flex-1 min-w-[180px] space-y-1 text-sm">
            <span className="font-medium text-[var(--ink)]">
              {isAr ? "اسم المنطقة (عربي) *" : "Zone Name (Arabic) *"}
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
              {isAr ? "اسم المنطقة (إنجليزي)" : "Zone Name (English)"}
            </span>
            <input
              value={nameEn}
              onChange={(e) => setNameEn(e.target.value)}
              className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3"
            />
          </label>
          <label className="w-44 space-y-1 text-sm">
            <span className="font-medium text-[var(--ink)]">
              {isAr ? "النوع" : "Type"}
            </span>
            <select
              value={zoneType}
              onChange={(e) => setZoneType(e.target.value)}
              className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3"
            >
              <option value="phase">{isAr ? "مرحلة" : "Phase"}</option>
              <option value="building">{isAr ? "مبنى" : "Building"}</option>
              <option value="floor">{isAr ? "طابق" : "Floor"}</option>
              <option value="area">{isAr ? "منطقة" : "Area"}</option>
              <option value="unit">{isAr ? "وحدة" : "Unit"}</option>
              <option value="external">{isAr ? "خارجي" : "External"}</option>
            </select>
          </label>
          <Button type="submit" disabled={createZone.isPending} className="gap-2">
            <Plus className="h-4 w-4" />
            {isAr ? "إضافة منطقة" : "Add Zone"}
          </Button>
        </form>
      </Card>

      {zonesQuery.isLoading ? (
        <div className="space-y-3">
          {Array.from({ length: 4 }).map((_, i) => (
            <Card key={i} className="h-16 animate-pulse" />
          ))}
        </div>
      ) : zones.length === 0 ? (
        <Card className="p-8 text-center">
          <Layers className="mx-auto h-8 w-8 text-[var(--ink-3)]" />
          <p className="mt-2 text-sm text-[var(--ink-2)]">
            {isAr ? "لا توجد مناطق مضافة بعد" : "No zones added yet"}
          </p>
        </Card>
      ) : (
        <div className="space-y-2">
          {zones.map((z) => (
            <Card key={z.id} className="flex items-center justify-between p-4">
              <div>
                <div className="font-medium text-[var(--ink)]">
                  {isAr ? z.nameAr : z.nameEn || z.nameAr}
                </div>
                <div className="text-xs text-[var(--ink-3)]">
                  {z.code} · {z.zoneType}
                </div>
              </div>
              <Chip>{z.isArchived ? (isAr ? "مؤرشف" : "Archived") : z.zoneType}</Chip>
            </Card>
          ))}
        </div>
      )}
    </div>
  );
}
