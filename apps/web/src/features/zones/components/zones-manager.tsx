"use client";

import { useMemo, useState, type FormEvent } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useQueryClient } from "@tanstack/react-query";
import { Layers, Plus, Trash2, Move, Building2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { PageHeader } from "@/components/shell/page-header";
import { projectKeys } from "@/features/projects/keys";
import { useAuth } from "@/features/auth/auth-provider";
import {
  useArchiveZone,
  useCreateZone,
  useGenerateFloors,
  useMoveZone,
  useProjectZones,
  useRenameZone,
} from "../queries";
import type { ZoneItem } from "../api";

export function ZonesManager({ projectId }: { projectId: string }) {
  const locale = useLocale();
  const isAr = locale === "ar";
  const t = useTranslations("zones");
  const { can, user } = useAuth();
  const tenantId = user?.tenantId;
  const canManage = can("core.zone.manage");
  const qc = useQueryClient();

  const zonesQuery = useProjectZones(projectId);
  const createZone = useCreateZone(projectId);
  const renameZone = useRenameZone(projectId);
  const moveZone = useMoveZone(projectId);
  const archiveZone = useArchiveZone(projectId);
  const generateFloors = useGenerateFloors(projectId);

  const zones = useMemo(() => zonesQuery.data?.data ?? [], [zonesQuery.data]);

  const invalidateSetup = () => {
    qc.invalidateQueries({ queryKey: projectKeys.setup(tenantId, projectId) });
    qc.invalidateQueries({ queryKey: projectKeys.setupSteps(tenantId, projectId) });
    qc.invalidateQueries({ queryKey: projectKeys.readiness(tenantId, projectId) });
    qc.invalidateQueries({ queryKey: projectKeys.detail(tenantId, projectId) });
  };

  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [zoneType, setZoneType] = useState("building");
  const [parentId, setParentId] = useState<string>("");
  const [editingId, setEditingId] = useState<string | null>(null);
  const [editNameAr, setEditNameAr] = useState("");
  const [editNameEn, setEditNameEn] = useState("");
  const [moveTarget, setMoveTarget] = useState<string>("");
  const [moveParent, setMoveParent] = useState<string>("");

  // floor gen
  const [genBuilding, setGenBuilding] = useState<string>("");
  const [basements, setBasements] = useState(0);
  const [floors, setFloors] = useState(3);
  const [roof, setRoof] = useState(false);

  const childrenByParent = useMemo(() => {
    const map = new Map<string | null, ZoneItem[]>();
    for (const z of zones) {
      const key = z.parentId ?? null;
      if (!map.has(key)) map.set(key, []);
      map.get(key)!.push(z);
    }
    for (const arr of map.values()) arr.sort((a, b) => a.sortOrder - b.sortOrder);
    return map;
  }, [zones]);

  function renderTree(parent: string | null, depth: number): React.ReactElement[] {
    const items = childrenByParent.get(parent) ?? [];
    return items.map((z) => (
      <div key={z.id} className="space-y-2">
        <Card className="flex flex-wrap items-center justify-between gap-3 p-3">
          <div className="flex items-center gap-2" style={{ paddingInlineStart: `${depth * 16}px` }}>
            <Layers className="h-4 w-4 text-[var(--brand)]" />
            <div>
              <div className="font-medium text-[var(--ink)]">
                {isAr ? z.nameAr : z.nameEn || z.nameAr}
              </div>
              <div className="text-xs text-[var(--ink-3)]">
                {z.code} · {z.zoneType} · depth {z.depth}
                {z.grossAreaM2 != null ? ` · ${z.grossAreaM2} m²` : ""}
              </div>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <Chip>{z.status}</Chip>
            {canManage ? (
              <>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setEditingId(z.id);
                    setEditNameAr(z.nameAr);
                    setEditNameEn(z.nameEn ?? "");
                  }}
                >
                  {t("rename")}
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setMoveTarget(z.id);
                    setMoveParent(z.parentId ?? "");
                  }}
                >
                  <Move className="h-3 w-3" />
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    if (confirm(t("archiveConfirm"))) {
                      archiveZone.mutate(
                        { zoneId: z.id, ifMatch: String(z.rowVersion) },
                        { onSuccess: invalidateSetup },
                      );
                    }
                  }}
                  disabled={archiveZone.isPending}
                >
                  <Trash2 className="h-3 w-3" />
                </Button>
              </>
            ) : null}
          </div>
        </Card>
        {editingId === z.id ? (
          <Card className="flex flex-wrap items-end gap-3 p-3">
            <input
              value={editNameAr}
              onChange={(e) => setEditNameAr(e.target.value)}
              className="h-9 rounded border border-[var(--line)] bg-[var(--surface)] px-2 text-sm"
              placeholder={t("arabicName")}
            />
            <input
              value={editNameEn}
              onChange={(e) => setEditNameEn(e.target.value)}
              className="h-9 rounded border border-[var(--line)] bg-[var(--surface)] px-2 text-sm"
              placeholder={t("englishName")}
            />
            <Button
              size="sm"
              onClick={() => {
                renameZone.mutate(
                  { zoneId: z.id, body: { nameAr: editNameAr, nameEn: editNameEn || null }, ifMatch: String(z.rowVersion) },
                  { onSuccess: () => { setEditingId(null); invalidateSetup(); } },
                );
              }}
            >
              {t("save")}
            </Button>
            <Button size="sm" variant="outline" onClick={() => setEditingId(null)}>
              {t("cancel")}
            </Button>
          </Card>
        ) : null}
        {moveTarget === z.id ? (
          <Card className="flex flex-wrap items-end gap-3 p-3">
            <label className="text-xs">
              {t("newParent")}
              <select
                value={moveParent}
                onChange={(e) => setMoveParent(e.target.value)}
                className="ms-2 h-9 rounded border border-[var(--line)] bg-[var(--surface)] px-2 text-sm"
              >
                <option value="">{t("root")}</option>
                {zones
                  .filter((x) => x.id !== z.id)
                  .map((x) => (
                    <option key={x.id} value={x.id}>
                      {x.code} · {isAr ? x.nameAr : x.nameEn || x.nameAr}
                    </option>
                  ))}
              </select>
            </label>
            <Button
              size="sm"
              onClick={() => {
                moveZone.mutate(
                  {
                    zoneId: z.id,
                    body: { newParentId: moveParent || null, sortOrder: z.sortOrder },
                    ifMatch: String(z.rowVersion),
                  },
                  { onSuccess: () => { setMoveTarget(""); invalidateSetup(); } },
                );
              }}
            >
              {t("move")}
            </Button>
            <Button size="sm" variant="outline" onClick={() => setMoveTarget("")}>
              {t("cancel")}
            </Button>
          </Card>
        ) : null}
        {renderTree(z.id, depth + 1)}
      </div>
    ));
  }

  async function handleCreate(e: FormEvent) {
    e.preventDefault();
    if (!nameAr.trim()) return;
    await createZone.mutateAsync(
      {
        projectId,
        code: `Z-${Date.now().toString(36).toUpperCase()}`,
        sortOrder: zones.length + 1,
        nameAr: nameAr.trim(),
        nameEn: nameEn.trim() || null,
        zoneType,
        parentId: parentId || null,
      } as never,
    );
    setNameAr("");
    setNameEn("");
    setParentId("");
    invalidateSetup();
  }

  async function handleGenerate(e: FormEvent) {
    e.preventDefault();
    if (!genBuilding) return;
    await generateFloors.mutateAsync({
      buildingZoneId: genBuilding,
      basements,
      floors,
      roof,
    } as never);
    invalidateSetup();
  }

  return (
    <div className="space-y-6 p-6">
      <PageHeader
        title={t("title")}
        subtitle={
          t("subtitle")
        }
      />

      {canManage ? (
        <Card className="p-5">
          <form onSubmit={handleCreate} className="flex flex-wrap items-end gap-3">
            <label className="flex-1 min-w-[180px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("zoneNameArabic")}</span>
              <input required value={nameAr} onChange={(e) => setNameAr(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="flex-1 min-w-[180px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("nameEnglish")}</span>
              <input value={nameEn} onChange={(e) => setNameEn(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="w-40 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("parent")}</span>
              <select value={parentId} onChange={(e) => setParentId(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="">{t("root")}</option>
                {zones.map((z) => (
                  <option key={z.id} value={z.id}>
                    {z.code} · {isAr ? z.nameAr : z.nameEn || z.nameAr}
                  </option>
                ))}
              </select>
            </label>
            <label className="w-40 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("type")}</span>
              <select value={zoneType} onChange={(e) => setZoneType(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="building">{t("building")}</option>
                <option value="floor">{t("floor")}</option>
                <option value="area">{t("area")}</option>
                <option value="phase">{t("phase")}</option>
              </select>
            </label>
            <Button type="submit" disabled={createZone.isPending} className="gap-2">
              <Plus className="h-4 w-4" /> {t("add")}
            </Button>
          </form>
        </Card>
      ) : null}

      {canManage ? (
        <Card className="p-5">
          <h3 className="mb-3 text-sm font-semibold text-[var(--ink)]">{t("generateFloors")}</h3>
          <form onSubmit={handleGenerate} className="flex flex-wrap items-end gap-3">
            <label className="w-52 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("building")}</span>
              <select required value={genBuilding} onChange={(e) => setGenBuilding(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="">{t("select")}</option>
                {zones.filter((z) => z.zoneType === "building").map((z) => (
                  <option key={z.id} value={z.id}>{z.code} · {isAr ? z.nameAr : z.nameEn || z.nameAr}</option>
                ))}
              </select>
            </label>
            <label className="w-24 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("basements")}</span>
              <input type="number" min={0} value={basements} onChange={(e) => setBasements(Number(e.target.value))} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="w-24 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("floors")}</span>
              <input type="number" min={1} value={floors} onChange={(e) => setFloors(Number(e.target.value))} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" checked={roof} onChange={(e) => setRoof(e.target.checked)} />
              {t("roof")}
            </label>
            <Button type="submit" disabled={generateFloors.isPending || !genBuilding} className="gap-2">
              <Building2 className="h-4 w-4" /> {t("generate")}
            </Button>
          </form>
        </Card>
      ) : null}

      {zonesQuery.isLoading ? (
        <div className="space-y-3">{Array.from({ length: 4 }).map((_, i) => <Card key={i} className="h-16 animate-pulse" />)}</div>
      ) : zones.length === 0 ? (
        <Card className="p-8 text-center">
          <Layers className="mx-auto h-8 w-8 text-[var(--ink-3)]" />
          <p className="mt-2 text-sm text-[var(--ink-2)]">{t("noZones")}</p>
        </Card>
      ) : (
        <div className="space-y-2">{renderTree(null, 0)}</div>
      )}
    </div>
  );
}