"use client";

import { useMemo, useState, type FormEvent } from "react";
import { useLocale, useTranslations } from "next-intl";
import { FolderTree, Plus, ShieldOff, ShieldCheck } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useCanTenant } from "@/features/authorization";
import { useCostCodeTree, useCostCodeUsage, useCreateCostCode, useDeactivateCostCode, useMoveCostCode, useReactivateCostCode, useUpdateCostCode } from "../queries";
import type { CostCodeItem } from "../api";

export function CostCodeDirectory() {
  const locale = useLocale();
  const isAr = locale === "ar";
  const t = useTranslations("costCodes");
  const { can } = useAuth();
  // Cost codes are tenant-level master data; their API calls carry no project id, so
  // the project-membership narrowing in `effectivePermissions` must not gate them.
  const canManage = useCanTenant("core.cost_code.manage");
  const canView = can("core.cost_code.view");

  const treeQuery = useCostCodeTree();
  const createMutation = useCreateCostCode();
  const updateMutation = useUpdateCostCode();
  const moveMutation = useMoveCostCode();
  const deactivateMutation = useDeactivateCostCode();
  const reactivateMutation = useReactivateCostCode();

  const [editing, setEditing] = useState<CostCodeItem | null>(null);
  const [editNameAr, setEditNameAr] = useState("");
  const [editNameEn, setEditNameEn] = useState("");
  const [editSortOrder, setEditSortOrder] = useState("0");
  const [editCategory, setEditCategory] = useState("");
  const [editDefaultUnit, setEditDefaultUnit] = useState("");
  const [moving, setMoving] = useState<CostCodeItem | null>(null);
  const [moveParentId, setMoveParentId] = useState<string>("");

  const items = useMemo(() => treeQuery.data?.data ?? [], [treeQuery.data]);

  const [code, setCode] = useState("");
  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [isPostable, setIsPostable] = useState(true);
  const [parentId, setParentId] = useState<string>("");
  const [selectedUsage, setSelectedUsage] = useState<string | null>(null);
  const usageQuery = useCostCodeUsage(selectedUsage ?? undefined);

  const childrenByParent = useMemo(() => {
    const map = new Map<string | null, CostCodeItem[]>();
    for (const c of items) {
      const key = c.parentId ?? null;
      if (!map.has(key)) map.set(key, []);
      map.get(key)!.push(c);
    }
    for (const arr of map.values()) arr.sort((a, b) => a.sortOrder - b.sortOrder);
    return map;
  }, [items]);

  function renderTree(parent: string | null, depth: number): React.ReactElement[] {
    const nodes = childrenByParent.get(parent) ?? [];
    return nodes.map((c) => (
      <div key={c.id} className="space-y-1">
        <Card className="flex flex-wrap items-center justify-between gap-3 p-3">
          <div style={{ paddingInlineStart: `${depth * 16}px` }}>
            <div className="font-medium text-[var(--ink)]">
              {isAr ? c.nameAr : c.nameEn}
            </div>
            <div className="text-xs text-[var(--ink-3)]">
              {c.code} ·               {c.isPostable ? t("postable") : t("parent")} · {c.isActive ? t("active") : t("inactive")}
            </div>
          </div>
          <div className="flex items-center gap-2">
            <Chip>{c.category ?? t("none")}</Chip>
            {canManage ? (
              <>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setEditing(c);
                    setEditNameAr(c.nameAr);
                    setEditNameEn(c.nameEn);
                    setEditSortOrder(String(c.sortOrder));
                    setEditCategory(c.category ?? "");
                    setEditDefaultUnit(c.defaultUnitCode ?? "");
                  }}
                >
                  {t("edit")}
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setMoving(c);
                    setMoveParentId(c.parentId ?? "");
                  }}
                >
                  {t("move")}
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => setSelectedUsage(c.id)}
                >
                  {t("usage")}
                </Button>
                {c.isActive ? (
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => deactivateMutation.mutate({ id: c.id, ifMatch: String(c.rowVersion) })}
                    disabled={deactivateMutation.isPending}
                  >
                    <ShieldOff className="h-3 w-3" />
                  </Button>
                ) : (
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => reactivateMutation.mutate({ id: c.id, ifMatch: String(c.rowVersion) })}
                    disabled={reactivateMutation.isPending}
                  >
                    <ShieldCheck className="h-3 w-3" />
                  </Button>
                )}
              </>
            ) : null}
          </div>
        </Card>
        {renderTree(c.id, depth + 1)}
      </div>
    ));
  }

  async function handleCreate(e: FormEvent) {
    e.preventDefault();
    if (!code.trim() || !nameAr.trim() || !nameEn.trim()) return;
    await createMutation.mutateAsync({
      code: code.trim(),
      nameAr: nameAr.trim(),
      nameEn: nameEn.trim(),
      sortOrder: items.length + 1,
      isPostable,
      parentId: parentId || null,
    } as never);
    setCode("");
    setNameAr("");
    setNameEn("");
    setParentId("");
  }

  if (!canView) {
    return <div className="p-6 text-sm text-[var(--danger)]">{t("forbidden")}</div>;
  }

  return (
    <div className="space-y-6 p-6">
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
      />

      {canManage ? (
        <Card className="p-5">
          <form onSubmit={handleCreate} className="flex flex-wrap items-end gap-3">
            <label className="w-32 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("code")}</span>
              <input required value={code} onChange={(e) => setCode(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="flex-1 min-w-[160px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("nameArabic")}</span>
              <input required value={nameAr} onChange={(e) => setNameAr(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="flex-1 min-w-[160px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("nameEnglish")}</span>
              <input required value={nameEn} onChange={(e) => setNameEn(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="w-44 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("parent")}</span>
              <select value={parentId} onChange={(e) => setParentId(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="">{t("root")}</option>
                {items.map((c) => (
                  <option key={c.id} value={c.id}>{c.code} · {isAr ? c.nameAr : c.nameEn}</option>
                ))}
              </select>
            </label>
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" checked={isPostable} onChange={(e) => setIsPostable(e.target.checked)} />
              {t("postable")}
            </label>
            <Button type="submit" disabled={createMutation.isPending} className="gap-2">
              <Plus className="h-4 w-4" /> {t("add")}
            </Button>
          </form>
        </Card>
      ) : null}

      {selectedUsage ? (
        <Card className="p-4">
          <div className="flex items-center justify-between">
            <span className="text-sm font-medium">{t("usageTitle")}</span>
            <Button size="sm" variant="outline" onClick={() => setSelectedUsage(null)}>{t("close")}</Button>
          </div>
          <pre className="mt-2 overflow-auto text-xs">{JSON.stringify(usageQuery.data?.data ?? {}, null, 2)}</pre>
        </Card>
      ) : null}

      {editing ? (
        <Card className="p-5">
          <h3 className="mb-3 text-sm font-semibold text-[var(--ink)]">{t("editCostCode")}</h3>
          <form
            onSubmit={async (e) => {
              e.preventDefault();
              await updateMutation.mutateAsync({
                id: editing.id,
                body: {
                  nameAr: editNameAr.trim(),
                  nameEn: editNameEn.trim(),
                  sortOrder: Number(editSortOrder) || editing.sortOrder,
                  category: editCategory.trim() || null,
                  defaultUnitCode: editDefaultUnit.trim() || null,
                } as never,
                ifMatch: String(editing.rowVersion),
              });
              setEditing(null);
            }}
            className="flex flex-wrap items-end gap-3"
          >
            <label className="flex-1 min-w-[160px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("nameArabic")}</span>
              <input required value={editNameAr} onChange={(e) => setEditNameAr(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="flex-1 min-w-[160px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("nameEnglish")}</span>
              <input required value={editNameEn} onChange={(e) => setEditNameEn(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="w-24 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("sort")}</span>
              <input type="number" value={editSortOrder} onChange={(e) => setEditSortOrder(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="w-32 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("category")}</span>
              <input value={editCategory} onChange={(e) => setEditCategory(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="w-32 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("unit")}</span>
              <input value={editDefaultUnit} onChange={(e) => setEditDefaultUnit(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <Button type="submit" disabled={updateMutation.isPending}>{t("save")}</Button>
            <Button type="button" variant="outline" onClick={() => setEditing(null)}>{t("cancel")}</Button>
          </form>
        </Card>
      ) : null}

      {moving ? (
        <Card className="p-5">
          <h3 className="mb-3 text-sm font-semibold text-[var(--ink)]">{t("moveCostCode")}</h3>
          <div className="flex flex-wrap items-end gap-3">
            <label className="flex-1 min-w-[240px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("newParent")}</span>
              <select value={moveParentId} onChange={(e) => setMoveParentId(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="">{t("root")}</option>
                {items.filter((c) => c.id !== moving.id).map((c) => (
                  <option key={c.id} value={c.id}>{c.code} · {isAr ? c.nameAr : c.nameEn}</option>
                ))}
              </select>
            </label>
            <Button
              onClick={async () => {
                await moveMutation.mutateAsync({
                  id: moving.id,
                  body: { newParentId: moveParentId || null } as never,
                  ifMatch: String(moving.rowVersion),
                });
                setMoving(null);
              }}
              disabled={moveMutation.isPending}
            >
              {t("move")}
            </Button>
            <Button type="button" variant="outline" onClick={() => setMoving(null)}>{t("cancel")}</Button>
          </div>
        </Card>
      ) : null}

      {treeQuery.isLoading ? (
        <div className="space-y-3">{Array.from({ length: 4 }).map((_, i) => <Card key={i} className="h-16 animate-pulse" />)}</div>
      ) : items.length === 0 ? (
        <Card className="p-8 text-center">
          <FolderTree className="mx-auto h-8 w-8 text-[var(--ink-3)]" />
          <p className="mt-2 text-sm text-[var(--ink-2)]">{t("noCostCodes")}</p>
        </Card>
      ) : (
        <div className="space-y-2">{renderTree(null, 0)}</div>
      )}
    </div>
  );
}