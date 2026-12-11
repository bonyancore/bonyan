"use client";

import { useState, type FormEvent } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Package, Plus, Layers } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import type { WorkPackageItem } from "../api";
import { useCostCodeTree } from "@/features/cost-codes/queries";
import { useProjectZones } from "@/features/zones/queries";
import {
  useActivateWorkPackage,
  useApplyTemplate,
  useArchiveWorkPackage,
  useBulkCreateWorkPackages,
  useCompleteWorkPackage,
  useCreateWorkPackage,
  useHoldWorkPackage,
  useProjectWorkPackages,
  useReopenWorkPackage,
  useResumeWorkPackage,
  useSetWorkPackageCostCodes,
  useTradeTemplate,
  useTradeTemplates,
  useTrades,
  useUnarchiveWorkPackage,
  useUpdateWorkPackage,
} from "../queries";

export function WorkPackagesManager({ projectId }: { projectId: string }) {
  const locale = useLocale();
  const isAr = locale === "ar";
  const t = useTranslations("workPackages");
  const { can } = useAuth();
  const canManage = can("core.work_package.manage");
  const canApply = can("core.template.apply");

  const wpQuery = useProjectWorkPackages(projectId);
  const tradesQuery = useTrades();
  const templatesQuery = useTradeTemplates(undefined, canApply);
  const costCodesQuery = useCostCodeTree();
  const zonesQuery = useProjectZones(projectId);

  const createWp = useCreateWorkPackage(projectId);
  const bulkCreateWp = useBulkCreateWorkPackages(projectId);
  const applyTemplate = useApplyTemplate(projectId);
  const setCostCodes = useSetWorkPackageCostCodes(projectId);
  const updateWp = useUpdateWorkPackage(projectId);
  const activateWp = useActivateWorkPackage(projectId);
  const holdWp = useHoldWorkPackage(projectId);
  const resumeWp = useResumeWorkPackage(projectId);
  const completeWp = useCompleteWorkPackage(projectId);
  const reopenWp = useReopenWorkPackage(projectId);
  const archiveWp = useArchiveWorkPackage(projectId);
  const unarchiveWp = useUnarchiveWorkPackage(projectId);

  const [editing, setEditing] = useState<WorkPackageItem | null>(null);
  const [editNameAr, setEditNameAr] = useState("");
  const [editNameEn, setEditNameEn] = useState("");
  const [editDefaultUnit, setEditDefaultUnit] = useState("");
  const [editResponsibleUser, setEditResponsibleUser] = useState("");
  const [holdReason, setHoldReason] = useState("");
  const [holdingId, setHoldingId] = useState<string | null>(null);

  const items = wpQuery.data?.data?.items ?? [];
  const trades = tradesQuery.data?.data ?? [];
  const templates = templatesQuery.data?.data ?? [];
  const costCodes = costCodesQuery.data?.data ?? [];

  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [tradeId, setTradeId] = useState("");
  const [zoneId, setZoneId] = useState("");
  const [parentId, setParentId] = useState("");
  const [progressMethod, setProgressMethod] = useState("quantity");
  const [isTimeRelated, setIsTimeRelated] = useState(false);
  const [defaultUnitCode, setDefaultUnitCode] = useState("");
  const [responsibleUserId, setResponsibleUserId] = useState("");
  const [bulkNames, setBulkNames] = useState("");
  const [bulkTradeId, setBulkTradeId] = useState("");
  const [templateId, setTemplateId] = useState("");
  const previewQuery = useTradeTemplate(templateId || undefined);
  const [includeOptional, setIncludeOptional] = useState(false);
  const [selectedZones, setSelectedZones] = useState<string[]>([]);
  const [selectedTrades, setSelectedTrades] = useState<string[]>([]);
  const [zoneTypes, setZoneTypes] = useState("");
  const [selectedWp, setSelectedWp] = useState<string>("");
  const [selectedCostCodes, setSelectedCostCodes] = useState<string[]>([]);
  const [defaultCostCode, setDefaultCostCode] = useState<string>("");

  async function handleCreate(e: FormEvent) {
    e.preventDefault();
    if (!nameAr.trim() || !tradeId) return;
    await createWp.mutateAsync({
      projectId,
      nameAr: nameAr.trim(),
      nameEn: nameEn.trim() || nameAr.trim(),
      tradeId,
      zoneId: zoneId || null,
      parentId: parentId || null,
      progressMethod,
      isTimeRelated,
      defaultUnitCode: defaultUnitCode.trim() || null,
      responsibleUserId: responsibleUserId.trim() || null,
    } as never);
    setNameAr("");
    setNameEn("");
    setTradeId("");
    setZoneId("");
    setParentId("");
    setProgressMethod("quantity");
    setIsTimeRelated(false);
    setDefaultUnitCode("");
    setResponsibleUserId("");
  }

  async function handleApplyTemplate() {
    if (!templateId) return;
    await applyTemplate.mutateAsync({
      templateId,
      options: {
        includeOptionalTrades: includeOptional,
        zoneIds: selectedZones.length ? selectedZones : undefined,
        tradeIds: selectedTrades.length ? selectedTrades : undefined,
        zoneTypes: zoneTypes.trim() ? zoneTypes.split(",").map((s) => s.trim()).filter(Boolean) : undefined,
      },
    } as never);
  }

  async function handleAssignCostCodes() {
    if (!selectedWp || selectedCostCodes.length === 0) return;
    await setCostCodes.mutateAsync({
      id: selectedWp,
      body: { costCodeIds: selectedCostCodes, defaultCostCodeId: defaultCostCode || undefined } as never,
    });
    setSelectedWp("");
    setSelectedCostCodes([]);
    setDefaultCostCode("");
  }

  return (
    <div className="space-y-6 p-6">
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
      />

      {canApply ? (
        <Card className="p-5">
          <h3 className="mb-3 text-sm font-semibold text-[var(--ink)]">{t("applyTemplate")}</h3>
          <div className="flex flex-wrap items-end gap-3">
            <label className="flex-1 min-w-[240px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("template")}</span>
              <select
                value={templateId}
                onChange={(e) => setTemplateId(e.target.value)}
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3"
              >
                <option value="">{t("selectTemplate")}</option>
                {templates.map((t) => (
                  <option key={t.id} value={t.id}>
                    {isAr ? t.nameAr ?? t.nameEn : t.nameEn ?? t.nameAr} {t.projectType ? `(${t.projectType})` : ""}
                  </option>
                ))}
              </select>
            </label>
            <div className="mt-3 grid gap-3 md:grid-cols-2">
              <label className="flex items-center gap-2 text-sm">
                <input type="checkbox" checked={includeOptional} onChange={(e) => setIncludeOptional(e.target.checked)} />
                {t("includeOptional")}
              </label>
              <label className="space-y-1 text-sm">
                <span className="font-medium text-[var(--ink)]">{t("zoneTypes")}</span>
                <input value={zoneTypes} onChange={(e) => setZoneTypes(e.target.value)} placeholder="area,building" className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
              </label>
              <label className="space-y-1 text-sm">
                <span className="font-medium text-[var(--ink)]">{t("zones")}</span>
                <select multiple value={selectedZones} onChange={(e) => setSelectedZones(Array.from(e.target.selectedOptions, (o) => o.value))} className="h-20 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                  {(zonesQuery.data?.data ?? []).map((z) => (
                    <option key={z.id} value={z.id}>{isAr ? z.nameAr : z.nameEn || z.nameAr}</option>
                  ))}
                </select>
              </label>
              <label className="space-y-1 text-sm">
                <span className="font-medium text-[var(--ink)]">{t("trades")}</span>
                <select multiple value={selectedTrades} onChange={(e) => setSelectedTrades(Array.from(e.target.selectedOptions, (o) => o.value))} className="h-20 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                  {trades.map((t) => (
                    <option key={t.id} value={t.id}>{isAr ? t.nameAr : t.nameEn || t.nameAr}</option>
                  ))}
                </select>
              </label>
            </div>
            <Button onClick={handleApplyTemplate} disabled={!templateId || applyTemplate.isPending} className="gap-2 mt-3">
              <Layers className="h-4 w-4" /> {t("apply")}
            </Button>
          </div>
          {templatesQuery.isLoading ? <p className="mt-2 text-xs text-[var(--ink-3)]">{t("loading")}</p> : null}
          {templateId && previewQuery.data?.data ? (
            <div className="mt-4 rounded-lg border border-[var(--line)] p-3">
              <div className="mb-2 text-sm font-medium text-[var(--ink)]">{t("templatePreview")}</div>
              <div className="text-xs text-[var(--ink-3)] mb-2">
                {(isAr ? previewQuery.data.data.nameAr : previewQuery.data.data.nameEn) ?? ""}
                {previewQuery.data.data.descriptionAr || previewQuery.data.data.descriptionEn ? ` · ${isAr ? previewQuery.data.data.descriptionAr : previewQuery.data.data.descriptionEn}` : ""}
              </div>
              <ul className="space-y-1 text-sm">
                {(previewQuery.data.data.items ?? []).map((it) => (
                  <li key={it.id} className="flex items-center justify-between gap-2">
                    <span>{isAr ? it.tradeNameAr : it.tradeNameEn} <span className="text-xs text-[var(--ink-3)]">({it.tradeCode})</span></span>
                    <span className="text-xs text-[var(--ink-3)]">{it.scope} · {it.costCodeMode}</span>
                  </li>
                ))}
              </ul>
            </div>
          ) : null}
        </Card>
      ) : null}

      {canManage ? (
        <Card className="p-5">
          <h3 className="mb-3 text-sm font-semibold text-[var(--ink)]">{t("createWorkPackage")}</h3>
          <form onSubmit={handleCreate} className="flex flex-wrap items-end gap-3">
            <label className="flex-1 min-w-[180px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("nameArabic")}</span>
              <input required value={nameAr} onChange={(e) => setNameAr(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="flex-1 min-w-[180px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("nameEnglish")}</span>
              <input value={nameEn} onChange={(e) => setNameEn(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="w-52 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("trade")}</span>
              <select required value={tradeId} onChange={(e) => setTradeId(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="">{t("select")}</option>
                {trades.map((t) => (
                  <option key={t.id} value={t.id}>{isAr ? t.nameAr : t.nameEn || t.nameAr}</option>
                ))}
              </select>
            </label>
            <label className="w-44 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("zone")}</span>
              <select value={zoneId} onChange={(e) => setZoneId(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="">{t("none")}</option>
                {(zonesQuery.data?.data ?? []).map((z) => (
                  <option key={z.id} value={z.id}>{isAr ? z.nameAr : z.nameEn || z.nameAr}</option>
                ))}
              </select>
            </label>
            <label className="w-44 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("parent")}</span>
              <select value={parentId} onChange={(e) => setParentId(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="">{t("none")}</option>
                {items.map((wp) => (
                  <option key={wp.id} value={wp.id}>{isAr ? wp.nameAr : wp.nameEn || wp.nameAr}</option>
                ))}
              </select>
            </label>
            <label className="w-40 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("progressMethod")}</span>
              <select value={progressMethod} onChange={(e) => setProgressMethod(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="quantity">{t("quantity")}</option>
                <option value="percentage">{t("percentage")}</option>
                <option value="milestone">{t("milestone")}</option>
              </select>
            </label>
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" checked={isTimeRelated} onChange={(e) => setIsTimeRelated(e.target.checked)} />
              {t("timeRelated")}
            </label>
            <label className="w-32 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("unit")}</span>
              <input value={defaultUnitCode} onChange={(e) => setDefaultUnitCode(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="w-48 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("responsibleUser")}</span>
              <input value={responsibleUserId} onChange={(e) => setResponsibleUserId(e.target.value)} placeholder="UUID" className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <Button type="submit" disabled={createWp.isPending} className="gap-2">
              <Plus className="h-4 w-4" /> {t("add")}
            </Button>
          </form>
        </Card>
      ) : null}

      {canManage ? (
        <Card className="p-5">
          <h3 className="mb-3 text-sm font-semibold text-[var(--ink)]">{t("bulkCreate")}</h3>
          <div className="flex flex-wrap items-end gap-3">
            <label className="flex-1 min-w-[260px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("namesOnePerLine")}</span>
              <textarea value={bulkNames} onChange={(e) => setBulkNames(e.target.value)} rows={4} className="w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 py-2" />
            </label>
            <label className="w-52 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("trade")}</span>
              <select value={bulkTradeId} onChange={(e) => setBulkTradeId(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="">{t("select")}</option>
                {trades.map((t) => (<option key={t.id} value={t.id}>{isAr ? t.nameAr : t.nameEn || t.nameAr}</option>))}
              </select>
            </label>
            <Button
              onClick={async () => {
                const names = bulkNames.split("\n").map((s) => s.trim()).filter(Boolean);
                if (!bulkTradeId || names.length === 0) return;
                await bulkCreateWp.mutateAsync({
                  items: names.map((n) => ({ projectId, tradeId: bulkTradeId, nameAr: n, nameEn: n, progressMethod: "quantity", isTimeRelated: false })),
                } as never);
                setBulkNames("");
                setBulkTradeId("");
              }}
              disabled={!bulkTradeId || bulkCreateWp.isPending}
              className="gap-2"
            >
              <Plus className="h-4 w-4" /> {t("bulkAdd")}
            </Button>
          </div>
        </Card>
      ) : null}

      {editing ? (
        <Card className="p-5">
          <h3 className="mb-3 text-sm font-semibold text-[var(--ink)]">{t("editWorkPackage")}</h3>
          <form
            onSubmit={async (e) => {
              e.preventDefault();
              if (!editing) return;
              await updateWp.mutateAsync({
                id: editing.id,
                body: {
                  nameAr: editNameAr.trim() || null,
                  nameEn: editNameEn.trim() || null,
                  defaultUnitCode: editDefaultUnit.trim() || null,
                  responsibleUserId: editResponsibleUser.trim() || null,
                } as never,
                ifMatch: String(editing.rowVersion),
              });
              setEditing(null);
            }}
            className="flex flex-wrap items-end gap-3"
          >
            <label className="flex-1 min-w-[180px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("nameArabic")}</span>
              <input value={editNameAr} onChange={(e) => setEditNameAr(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="flex-1 min-w-[180px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("nameEnglish")}</span>
              <input value={editNameEn} onChange={(e) => setEditNameEn(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="w-40 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("defaultUnit")}</span>
              <input value={editDefaultUnit} onChange={(e) => setEditDefaultUnit(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <label className="w-64 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("responsibleUser")}</span>
              <input value={editResponsibleUser} onChange={(e) => setEditResponsibleUser(e.target.value)} placeholder="UUID" className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <Button type="submit" disabled={updateWp.isPending}>{t("save")}</Button>
            <Button type="button" variant="outline" onClick={() => setEditing(null)}>{t("cancel")}</Button>
          </form>
        </Card>
      ) : null}

      {holdingId ? (
        <Card className="p-5">
          <h3 className="mb-3 text-sm font-semibold text-[var(--ink)]">{t("holdWorkPackage")}</h3>
          <div className="flex flex-wrap items-end gap-3">
            <label className="flex-1 min-w-[240px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("reason")}</span>
              <input value={holdReason} onChange={(e) => setHoldReason(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3" />
            </label>
            <Button
              onClick={async () => {
                const wp = items.find((x) => x.id === holdingId);
                if (!wp) return;
                await holdWp.mutateAsync({ id: holdingId, body: { reason: holdReason }, ifMatch: String(wp.rowVersion) });
                setHoldingId(null);
                setHoldReason("");
              }}
              disabled={holdWp.isPending}
            >
              {t("hold")}
            </Button>
            <Button type="button" variant="outline" onClick={() => { setHoldingId(null); setHoldReason(""); }}>{t("cancel")}</Button>
          </div>
        </Card>
      ) : null}

      {canManage ? (
        <Card className="p-5">
          <h3 className="mb-3 text-sm font-semibold text-[var(--ink)]">{t("assignCostCodes")}</h3>
          <div className="flex flex-wrap items-end gap-3">
            <label className="w-60 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("workPackage")}</span>
              <select value={selectedWp} onChange={(e) => setSelectedWp(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="">{t("select")}</option>
                {items.map((wp) => (
                  <option key={wp.id} value={wp.id}>{isAr ? wp.nameAr : wp.nameEn || wp.nameAr}</option>
                ))}
              </select>
            </label>
            <label className="flex-1 min-w-[240px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("costCodes")}</span>
              <select
                multiple
                value={selectedCostCodes}
                onChange={(e) => setSelectedCostCodes(Array.from(e.target.selectedOptions, (o) => o.value))}
                className="h-24 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3"
              >
                {costCodes.map((c) => (
                  <option key={c.id} value={c.id}>{c.code} · {isAr ? c.nameAr : c.nameEn}</option>
                ))}
              </select>
            </label>
            <label className="w-44 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">{t("default")}</span>
              <select value={defaultCostCode} onChange={(e) => setDefaultCostCode(e.target.value)} className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3">
                <option value="">{t("none")}</option>
                {selectedCostCodes.map((id) => {
                  const c = costCodes.find((x) => x.id === id);
                  return c ? <option key={id} value={id}>{c.code}</option> : null;
                })}
              </select>
            </label>
            <Button onClick={handleAssignCostCodes} disabled={!selectedWp || selectedCostCodes.length === 0 || setCostCodes.isPending} className="gap-2">
              {t("assign")}
            </Button>
          </div>
        </Card>
      ) : null}

      {wpQuery.isLoading ? (
        <div className="space-y-3">{Array.from({ length: 4 }).map((_, i) => <Card key={i} className="h-16 animate-pulse" />)}</div>
      ) : items.length === 0 ? (
        <Card className="p-8 text-center">
          <Package className="mx-auto h-8 w-8 text-[var(--ink-3)]" />
          <p className="mt-2 text-sm text-[var(--ink-2)]">{t("noWorkPackages")}</p>
        </Card>
      ) : (
        <div className="space-y-2">
          {items.map((wp) => (
            <Card key={wp.id} className="flex flex-wrap items-center justify-between gap-3 p-4">
              <div>
                <div className="font-medium text-[var(--ink)]">{isAr ? wp.nameAr : wp.nameEn || wp.nameAr}</div>
                <div className="text-xs text-[var(--ink-3)]">{wp.code} · {wp.tradeId}</div>
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <Chip>{wp.status}</Chip>
                {canManage ? (
                  <>
                    <Button size="sm" variant="outline" onClick={() => { setEditing(wp); setEditNameAr(wp.nameAr); setEditNameEn(wp.nameEn); setEditDefaultUnit(""); setEditResponsibleUser(""); }}>{t("edit")}</Button>
                    {wp.status === "planned" ? (
                      <Button size="sm" onClick={() => activateWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })} disabled={activateWp.isPending}>{t("activate")}</Button>
                    ) : null}
                    {wp.status === "active" ? (
                      <>
                        <Button size="sm" variant="outline" onClick={() => setHoldingId(wp.id)}>{t("hold")}</Button>
                        <Button size="sm" onClick={() => completeWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })} disabled={completeWp.isPending}>{t("complete")}</Button>
                      </>
                    ) : null}
                    {wp.status === "on_hold" ? (
                      <Button size="sm" onClick={() => resumeWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })} disabled={resumeWp.isPending}>{t("resume")}</Button>
                    ) : null}
                    {wp.status === "completed" ? (
                      <Button size="sm" variant="outline" onClick={() => reopenWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })} disabled={reopenWp.isPending}>{t("reopen")}</Button>
                    ) : null}
                    {wp.status !== "archived" ? (
                      <Button size="sm" variant="outline" onClick={() => archiveWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })} disabled={archiveWp.isPending}>{t("archive")}</Button>
                    ) : (
                      <Button size="sm" variant="outline" onClick={() => unarchiveWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })} disabled={unarchiveWp.isPending}>{t("unarchive")}</Button>
                    )}
                  </>
                ) : null}
              </div>
            </Card>
          ))}
        </div>
      )}
    </div>
  );
}