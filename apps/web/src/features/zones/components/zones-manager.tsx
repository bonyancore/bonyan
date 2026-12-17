"use client";

import { useMemo, useState, type FormEvent } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useQueryClient } from "@tanstack/react-query";
import { Building2, Layers, Move, Pencil, Plus, SearchX, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Checkbox, Field, Input, Select } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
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

const ZONE_TYPES = ["building", "floor", "area", "phase"] as const;

function zoneStatusTone(status: string): "ok" | "neutral" | "primary" {
  const normalized = status.toLowerCase();
  if (normalized === "active") return "ok";
  if (normalized === "archived") return "neutral";
  return "primary";
}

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
  const [archiveTarget, setArchiveTarget] = useState<ZoneItem | null>(null);

  // list filters
  const [search, setSearch] = useState("");
  const [typeFilter, setTypeFilter] = useState("all");

  // floor gen
  const [genBuilding, setGenBuilding] = useState<string>("");
  const [basements, setBasements] = useState(0);
  const [floors, setFloors] = useState(3);
  const [roof, setRoof] = useState(false);

  const searchTerm = search.trim().toLowerCase();
  const filterActive = Boolean(searchTerm) || typeFilter !== "all";

  const visibleIds = useMemo(() => {
    if (!filterActive) return null;
    const byId = new Map(zones.map((z) => [z.id, z]));
    const ids = new Set<string>();
    for (const zone of zones) {
      const matchesType = typeFilter === "all" || zone.zoneType === typeFilter;
      const matchesText =
        !searchTerm ||
        `${zone.code} ${zone.nameAr} ${zone.nameEn ?? ""}`.toLowerCase().includes(searchTerm);
      if (!matchesType || !matchesText) continue;
      let current: ZoneItem | undefined = zone;
      while (current) {
        ids.add(current.id);
        current = current.parentId ? byId.get(current.parentId) : undefined;
      }
    }
    return ids;
  }, [zones, filterActive, typeFilter, searchTerm]);

  const visibleZones = useMemo(
    () => (visibleIds ? zones.filter((zone) => visibleIds.has(zone.id)) : zones),
    [zones, visibleIds],
  );

  const childrenByParent = useMemo(() => {
    const map = new Map<string | null, ZoneItem[]>();
    for (const z of visibleZones) {
      const key = z.parentId ?? null;
      if (!map.has(key)) map.set(key, []);
      map.get(key)!.push(z);
    }
    for (const arr of map.values()) arr.sort((a, b) => a.sortOrder - b.sortOrder);
    return map;
  }, [visibleZones]);

  const zoneLabel = (zone: ZoneItem) => (isAr ? zone.nameAr : zone.nameEn || zone.nameAr);

  function renderTree(parent: string | null, depth: number): React.ReactElement[] {
    const items = childrenByParent.get(parent) ?? [];
    return items.map((z) => (
      <div key={z.id} className="space-y-2">
        <Card className="flex flex-wrap items-center justify-between gap-3 p-3 transition-shadow hover:shadow-hover">
          <div
            className="flex min-w-0 items-center gap-2.5"
            style={{ paddingInlineStart: `${Math.min(depth * 16, 64)}px` }}
          >
            <span className="grid size-8 shrink-0 place-items-center rounded-md bg-primary-50 text-primary">
              <Layers className="size-4" aria-hidden />
            </span>
            <div className="min-w-0">
              <div className="truncate font-medium text-foreground">{zoneLabel(z)}</div>
              <div className="flex flex-wrap items-center gap-1.5 text-caption text-muted-foreground">
                <span className="num font-mono">{z.code}</span>
                <span aria-hidden>·</span>
                <span>{t(z.zoneType as "building")}</span>
                {z.grossAreaM2 != null ? (
                  <>
                    <span aria-hidden>·</span>
                    <span className="num">
                      {z.grossAreaM2} m²
                    </span>
                  </>
                ) : null}
              </div>
            </div>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <StatusChip tone={zoneStatusTone(z.status)}>
              {t.has(`status.${z.status}` as "status.active")
                ? t(`status.${z.status}` as "status.active")
                : z.status}
            </StatusChip>
            {canManage ? (
              <>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setEditingId(z.id);
                    setMoveTarget("");
                    setEditNameAr(z.nameAr);
                    setEditNameEn(z.nameEn ?? "");
                  }}
                >
                  <Pencil className="size-3.5" aria-hidden />
                  <span>{t("rename")}</span>
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  aria-label={t("move")}
                  title={t("move")}
                  onClick={() => {
                    setMoveTarget(z.id);
                    setEditingId(null);
                    setMoveParent(z.parentId ?? "");
                  }}
                >
                  <Move className="size-3.5" aria-hidden />
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  aria-label={t("archiveLabel")}
                  title={t("archiveLabel")}
                  onClick={() => {
                    setArchiveTarget(z);
                  }}
                  disabled={archiveZone.isPending}
                >
                  <Trash2 className="size-3.5" aria-hidden />
                </Button>
              </>
            ) : null}
          </div>
        </Card>

        {editingId === z.id ? (
          <Card className="space-y-3 p-4">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <Field id={`zone-ar-${z.id}`} label={t("arabicName")}>
                <Input
                  id={`zone-ar-${z.id}`}
                  value={editNameAr}
                  onChange={(e) => setEditNameAr(e.target.value)}
                />
              </Field>
              <Field id={`zone-en-${z.id}`} label={t("englishName")}>
                <Input
                  id={`zone-en-${z.id}`}
                  value={editNameEn}
                  onChange={(e) => setEditNameEn(e.target.value)}
                />
              </Field>
            </div>
            <div className="flex flex-wrap items-center gap-2">
              <Button
                size="sm"
                onClick={() => {
                  renameZone.mutate(
                    {
                      zoneId: z.id,
                      body: { nameAr: editNameAr, nameEn: editNameEn || null },
                      ifMatch: String(z.rowVersion),
                    },
                    {
                      onSuccess: () => {
                        setEditingId(null);
                        invalidateSetup();
                      },
                    },
                  );
                }}
              >
                {t("save")}
              </Button>
              <Button size="sm" variant="outline" onClick={() => setEditingId(null)}>
                {t("cancel")}
              </Button>
            </div>
          </Card>
        ) : null}

        {moveTarget === z.id ? (
          <Card className="space-y-3 p-4">
            <Field id={`zone-parent-${z.id}`} label={t("newParent")}>
              <Select
                id={`zone-parent-${z.id}`}
                value={moveParent}
                onChange={(e) => setMoveParent(e.target.value)}
              >
                <option value="">{t("root")}</option>
                {zones
                  .filter((x) => x.id !== z.id)
                  .map((x) => (
                    <option key={x.id} value={x.id}>
                      {x.code} · {zoneLabel(x)}
                    </option>
                  ))}
              </Select>
            </Field>
            <div className="flex flex-wrap items-center gap-2">
              <Button
                size="sm"
                onClick={() => {
                  moveZone.mutate(
                    {
                      zoneId: z.id,
                      body: { newParentId: moveParent || null, sortOrder: z.sortOrder },
                      ifMatch: String(z.rowVersion),
                    },
                    {
                      onSuccess: () => {
                        setMoveTarget("");
                        invalidateSetup();
                      },
                    },
                  );
                }}
              >
                {t("move")}
              </Button>
              <Button size="sm" variant="outline" onClick={() => setMoveTarget("")}>
                {t("cancel")}
              </Button>
            </div>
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
    <div className="space-y-6">
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      {canManage ? (
        <Card className="space-y-3 p-5">
          <h2 className="text-h2 text-foreground">{t("add")}</h2>
          <form onSubmit={handleCreate} className="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-5">
            <Field id="zone-name-ar" label={t("zoneNameArabic")} required>
              <Input
                id="zone-name-ar"
                required
                value={nameAr}
                onChange={(e) => setNameAr(e.target.value)}
              />
            </Field>
            <Field id="zone-name-en" label={t("nameEnglish")}>
              <Input
                id="zone-name-en"
                value={nameEn}
                onChange={(e) => setNameEn(e.target.value)}
              />
            </Field>
            <Field id="zone-parent" label={t("parent")}>
              <Select
                id="zone-parent"
                value={parentId}
                onChange={(e) => setParentId(e.target.value)}
              >
                <option value="">{t("root")}</option>
                {zones.map((z) => (
                  <option key={z.id} value={z.id}>
                    {z.code} · {zoneLabel(z)}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="zone-type" label={t("type")}>
              <Select
                id="zone-type"
                value={zoneType}
                onChange={(e) => setZoneType(e.target.value)}
              >
                {ZONE_TYPES.map((type) => (
                  <option key={type} value={type}>
                    {t(type)}
                  </option>
                ))}
              </Select>
            </Field>
            <div className="flex items-end">
              <Button type="submit" disabled={createZone.isPending} className="gap-2">
                <Plus className="size-4" aria-hidden />
                <span>{t("add")}</span>
              </Button>
            </div>
          </form>
        </Card>
      ) : null}

      {canManage ? (
        <Card className="space-y-3 p-5">
          <h2 className="text-h2 text-foreground">{t("generateFloors")}</h2>
          <form
            onSubmit={handleGenerate}
            className="grid grid-cols-1 items-end gap-3 sm:grid-cols-2 lg:grid-cols-5"
          >
            <Field id="gen-building" label={t("building")} required>
              <Select
                id="gen-building"
                required
                value={genBuilding}
                onChange={(e) => setGenBuilding(e.target.value)}
              >
                <option value="">{t("select")}</option>
                {zones
                  .filter((z) => z.zoneType === "building")
                  .map((z) => (
                    <option key={z.id} value={z.id}>
                      {z.code} · {zoneLabel(z)}
                    </option>
                  ))}
              </Select>
            </Field>
            <Field id="gen-basements" label={t("basements")}>
              <Input
                id="gen-basements"
                type="number"
                min={0}
                className="num"
                value={basements}
                onChange={(e) => setBasements(Number(e.target.value))}
              />
            </Field>
            <Field id="gen-floors" label={t("floors")}>
              <Input
                id="gen-floors"
                type="number"
                min={1}
                className="num"
                value={floors}
                onChange={(e) => setFloors(Number(e.target.value))}
              />
            </Field>
            <label className="flex h-10 items-center gap-2 text-ui text-foreground">
                              <Checkbox
                  checked={roof}
                  onCheckedChange={setRoof}
                />
              <span>{t("roof")}</span>
            </label>
            <div className="flex items-end">
              <Button
                type="submit"
                disabled={generateFloors.isPending || !genBuilding}
                className="gap-2"
              >
                <Building2 className="size-4" aria-hidden />
                <span>{t("generate")}</span>
              </Button>
            </div>
          </form>
        </Card>
      ) : null}

      <Card className="flex flex-col gap-3 p-4 sm:flex-row sm:items-end">
        <Field id="zone-search" label={t("searchLabel")} className="flex-1">
          <Input
            id="zone-search"
            type="search"
            placeholder={t("searchPlaceholder")}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
        </Field>
        <Field id="zone-type-filter" label={t("filterType")} className="sm:w-48">
          <Select
            id="zone-type-filter"
            value={typeFilter}
            onChange={(e) => setTypeFilter(e.target.value)}
          >
            <option value="all">{t("allTypes")}</option>
            {ZONE_TYPES.map((type) => (
              <option key={type} value={type}>
                {t(type)}
              </option>
            ))}
          </Select>
        </Field>
        <p className="text-caption text-muted-foreground sm:pb-2.5" aria-live="polite">
          {t("showingCount", { shown: visibleZones.length, total: zones.length })}
        </p>
      </Card>

      {zonesQuery.isLoading ? (
        <div className="space-y-3">
          {Array.from({ length: 4 }).map((_, i) => (
            <Card key={i} className="h-16 animate-pulse" />
          ))}
        </div>
      ) : zones.length === 0 ? (
        <EmptyState
          icon={<Layers className="size-8" aria-hidden />}
          title={t("noZones")}
          description={t("emptyDescription")}
        />
      ) : visibleZones.length === 0 ? (
        <EmptyState
          icon={<SearchX className="size-8" aria-hidden />}
          title={t("noMatchesTitle")}
          description={t("noMatchesDescription")}
          action={
            <Button
              variant="outline"
              onClick={() => {
                setSearch("");
                setTypeFilter("all");
              }}
            >
              {t("clearFilters")}
            </Button>
          }
        />
      ) : (
        <div className="space-y-2">{renderTree(null, 0)}</div>
      )}

      <ConfirmDialog
        open={Boolean(archiveTarget)}
        onOpenChange={(open) => {
          if (!open) setArchiveTarget(null);
        }}
        title={t("archiveConfirm")}
        confirmLabel={t("archiveLabel")}
        cancelLabel={t("cancel")}
        tone="danger"
        loading={archiveZone.isPending}
        onConfirm={() => {
          if (!archiveTarget) return;
          archiveZone.mutate(
            { zoneId: archiveTarget.id, ifMatch: String(archiveTarget.rowVersion) },
            {
              onSuccess: () => {
                setArchiveTarget(null);
                invalidateSetup();
              },
            },
          );
        }}
      />
    </div>
  );
}
