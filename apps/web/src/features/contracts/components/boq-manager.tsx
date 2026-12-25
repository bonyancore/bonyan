"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, Inbox, Pencil, Plus, Search, Trash2, Upload } from "lucide-react";

import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { useActiveProject } from "@/features/projects/active-project";
import { useProjectWorkPackages } from "@/features/work-packages/queries";
import { useCostCodeTree } from "@/features/cost-codes/queries";
import { formatNumber } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { contractKeys } from "../keys";
import { useBoqItems, useBoqItemsPage, useBoqTree, useContract } from "../queries";
import {
  commitBoqImport,
  createBoqItem,
  deleteBoqItem,
  previewBoqImport,
  updateBoqItem,
  uploadBoqImport,
  type BoqImportPreview,
  type BoqItem,
  type BoqTreeNode,
} from "../api";

export function BoqManager({ contractId }: { contractId: string }) {
  const t = useTranslations("contracts");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user, can } = useAuth();
  const qc = useQueryClient();
  const { push } = useToast();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;
  const canManageBoq = can(PERMISSIONS.CONTRACTS_BOQ_MANAGE);
  const tCommon = useTranslations("common");

  const [createOpen, setCreateOpen] = useState(false);
  const [itemNo, setItemNo] = useState("");
  const [itemKind, setItemKind] = useState("line");
  const [descAr, setDescAr] = useState("");
  const [descEn, setDescEn] = useState("");
  const [unitCode, setUnitCode] = useState("");
  const [qty, setQty] = useState("");
  const [rate, setRate] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);

  const [editingItem, setEditingItem] = useState<BoqItem | null>(null);
  const [editDescAr, setEditDescAr] = useState("");
  const [editDescEn, setEditDescEn] = useState("");
  const [editUnitCode, setEditUnitCode] = useState("");
  const [editQty, setEditQty] = useState("");
  const [editRate, setEditRate] = useState("");
  const [editWpId, setEditWpId] = useState("");
  const [editCcId, setEditCcId] = useState("");

  const [importOpen, setImportOpen] = useState(false);
  const [importFile, setImportFile] = useState<File | null>(null);
  const [importBatchId, setImportBatchId] = useState<string | null>(null);
  const [importPreview, setImportPreview] = useState<BoqImportPreview | null>(null);
  const [importError, setImportError] = useState<string | null>(null);

  const invalidateBoq = () => {
    void qc.invalidateQueries({ queryKey: contractKeys.detail(tenantId, contractId) });
  };

  const createMutation = useMutation({
    mutationFn: () =>
      createBoqItem(contractId, {
        itemNo: itemNo.trim(),
        kind: itemKind,
        descriptionAr: descAr.trim() || null,
        descriptionEn: descEn.trim() || null,
        unitCode: unitCode.trim() || null,
        originalQty: Number(qty) || 0,
        originalRate: Number(rate) || 0,
      }),
    onSuccess: () => {
      setCreateOpen(false);
      setItemNo("");
      setDescAr("");
      setDescEn("");
      setUnitCode("");
      setQty("");
      setRate("");
      setActionError(null);
      invalidateBoq();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const updateMutation = useMutation({
    mutationFn: () =>
      updateBoqItem(contractId, editingItem!.id, {
        descriptionAr: editDescAr.trim() || null,
        descriptionEn: editDescEn.trim() || null,
        unitCode: editUnitCode.trim() || null,
        originalQty: Number(editQty) || 0,
        originalRate: Number(editRate) || 0,
        parentId: editingItem?.parentId ?? null,
        workPackageId: editWpId || null,
        costCodeId: editCcId || null,
      }),
    onSuccess: () => {
      setEditingItem(null);
      setActionError(null);
      push(t("boqItemUpdatedOk"), "ok");
      invalidateBoq();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const deleteMutation = useMutation({
    mutationFn: (itemId: string) => deleteBoqItem(contractId, itemId),
    onSuccess: () => {
      setActionError(null);
      invalidateBoq();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const uploadImportMutation = useMutation({
    mutationFn: async (file: File) => {
      const batch = await uploadBoqImport(contractId, file);
      const batchId = batch.batchId ?? batch.id;
      if (!batchId) {
        return { batchId: null, preview: null };
      }
      const preview = await previewBoqImport(contractId, batchId);
      return { batchId, preview };
    },
    onSuccess: ({ batchId, preview }) => {
      setImportError(null);
      setImportBatchId(batchId);
      setImportPreview(preview);
    },
    onError: (err) => setImportError(tErrors(resolveErrorKey(err))),
  });

  const commitImportMutation = useMutation({
    mutationFn: (batchId: string) => commitBoqImport(contractId, batchId),
    onSuccess: () => {
      setImportOpen(false);
      setImportFile(null);
      setImportBatchId(null);
      setImportPreview(null);
      setImportError(null);
      push(t("boqImportCommittedOk"), "ok");
      invalidateBoq();
    },
    onError: (err) => setImportError(tErrors(resolveErrorKey(err))),
  });

  const { activeProjectId } = useActiveProject();
  const contractQuery = useContract(contractId);
  const projectId = contractQuery.data?.projectId ?? activeProjectId ?? undefined;
  const wpQuery = useProjectWorkPackages(projectId);
  const ccQuery = useCostCodeTree();

  const [mode, setMode] = useState<"flat" | "tree">("flat");
  const [search, setSearch] = useState("");
  const [kindFilter, setKindFilter] = useState("");
  const [page, setPage] = useState(1);
  const pageSize = 25;

  const flatQuery = useBoqItems(contractId);
  const pageQuery = useBoqItemsPage(contractId, { page, pageSize, search: search.trim() || undefined });
  const treeQuery = useBoqTree(contractId);
  const isLoading = mode === "flat" ? pageQuery.isLoading : treeQuery.isLoading;
  const isError = mode === "flat" ? pageQuery.isError : treeQuery.isError;
  const error = mode === "flat" ? pageQuery.error : treeQuery.error;

  const wpOptions = useMemo(() => wpQuery.data?.data?.items ?? [], [wpQuery.data]);
  const ccOptions = useMemo(() => ccQuery.data?.data ?? [], [ccQuery.data]);

  const wpNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const wp of wpOptions) {
      map.set(wp.id, wp.code ?? wp.nameEn ?? wp.nameAr ?? wp.id);
    }
    return map;
  }, [wpOptions]);

  const ccNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const c of ccOptions) {
      map.set(c.id, c.code ?? c.nameEn ?? c.nameAr ?? c.id);
    }
    return map;
  }, [ccOptions]);

  const descriptionFor = (item: { descriptionAr: string | null; descriptionEn: string | null }) =>
    locale === "ar" ? (item.descriptionAr ?? item.descriptionEn ?? "—") : (item.descriptionEn ?? item.descriptionAr ?? "—");

  const flatRows = useMemo(() => {
    let rows = pageQuery.data?.items ?? [];
    if (kindFilter) rows = rows.filter((item) => item.kind === kindFilter);
    return rows;
  }, [pageQuery.data, kindFilter]);
  const totalCount = pageQuery.data?.totalCount ?? 0;
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));

  const treeRows = useMemo(() => {
    const result: { item: BoqItem; depth: number }[] = [];
    const walk = (nodes: BoqTreeNode[], depth: number) => {
      for (const node of nodes) {
        if (kindFilter && node.item.kind !== kindFilter) {
        } else {
          const q = search.toLowerCase();
          const matches = !search || node.item.itemNo.toLowerCase().includes(q) || (node.item.descriptionAr ?? "").toLowerCase().includes(q) || (node.item.descriptionEn ?? "").toLowerCase().includes(q);
          if (matches) {
            result.push({ item: node.item, depth });
          }
        }
        walk(node.children ?? [], depth + 1);
      }
    };
    walk((treeQuery.data ?? []) as BoqTreeNode[], 0);
    return result;
  }, [treeQuery.data, kindFilter, search]);

  const rows = mode === "flat" ? flatRows.map((item) => ({ item, depth: 0 })) : treeRows;

  const kinds = useMemo(() => {
    const set = new Set<string>();
    for (const item of flatQuery.data ?? []) set.add(item.kind);
    return Array.from(set);
  }, [flatQuery.data]);

  const openEdit = (item: BoqItem) => {
    setEditDescAr(item.descriptionAr ?? "");
    setEditDescEn(item.descriptionEn ?? "");
    setEditUnitCode(item.unitCode ?? "");
    setEditQty(String(item.currentQty ?? 0));
    setEditRate(item.currentRate != null ? String(item.currentRate) : "0");
    setEditWpId(item.workPackageId ?? "");
    setEditCcId(item.costCodeId ?? "");
    setActionError(null);
    setEditingItem(item);
  };

  const resetImport = () => {
    setImportFile(null);
    setImportBatchId(null);
    setImportPreview(null);
    setImportError(null);
  };

  const previewErrors = importPreview?.errors ?? importPreview?.issues ?? [];
  const previewRows = importPreview?.totalRows ?? importPreview?.rowCount ?? null;

  return (
    <>
      <PageHeader
        title={t("boqTitle")}
        subtitle={contractQuery.data ? `${t("title")} ${contractQuery.data.contractNumber} · ${t("currentVersion")} ${contractQuery.data.currentVersionId ?? "—"}` : t("boqSubtitle")}
        breadcrumbs={[{ label: nav("home"), href: "/dashboard" }, { label: t("title"), href: "/contracts" }, { label: t("boqTitle") }]}
        actions={
          canManageBoq ? (
            <div className="flex flex-wrap items-center gap-2">
              <Button size="sm" variant="outline" onClick={() => { resetImport(); setImportOpen(true); }}>
                <Upload className="size-4" aria-hidden />
                {t("importBoq")}
              </Button>
              <Button size="sm" onClick={() => { setActionError(null); setCreateOpen(true); }}>
                <Plus className="size-4" aria-hidden />
                {t("addBoqItem")}
              </Button>
            </div>
          ) : null
        }
      />
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

      <ConfirmDialog
        open={createOpen}
        onOpenChange={setCreateOpen}
        title={t("addBoqItem")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={createMutation.isPending}
        disabled={!itemNo.trim()}
        onConfirm={() => createMutation.mutate()}
      >
        <div className="space-y-3">
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="boq-new-no" label={t("itemNo")} required>
              <Input id="boq-new-no" value={itemNo} onChange={(e) => setItemNo(e.target.value)} />
            </Field>
            <Field id="boq-new-kind" label={t("kind")}>
              <select
                id="boq-new-kind"
                value={itemKind}
                onChange={(e) => setItemKind(e.target.value)}
                className="h-10 w-full rounded-md border border-input bg-card px-3 text-ui"
              >
                <option value="line">line</option>
                <option value="group">group</option>
                <option value="lump_sum">lump_sum</option>
              </select>
            </Field>
          </div>
          <Field id="boq-new-ar" label={t("descriptionAr")}>
            <Input id="boq-new-ar" value={descAr} onChange={(e) => setDescAr(e.target.value)} />
          </Field>
          <Field id="boq-new-en" label={t("descriptionEn")}>
            <Input id="boq-new-en" dir="ltr" value={descEn} onChange={(e) => setDescEn(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-3">
            <Field id="boq-new-unit" label={t("unit")}>
              <Input id="boq-new-unit" value={unitCode} onChange={(e) => setUnitCode(e.target.value)} />
            </Field>
            <Field id="boq-new-qty" label={t("quantity")}>
              <Input id="boq-new-qty" type="number" className="num" value={qty} onChange={(e) => setQty(e.target.value)} />
            </Field>
            <Field id="boq-new-rate" label={t("rate")}>
              <Input id="boq-new-rate" type="number" className="num" value={rate} onChange={(e) => setRate(e.target.value)} />
            </Field>
          </div>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={Boolean(editingItem)}
        onOpenChange={(open) => { if (!open) setEditingItem(null); }}
        title={t("editBoqItemTitle")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={updateMutation.isPending}
        onConfirm={() => updateMutation.mutate()}
      >
        <div className="space-y-3">
          <Field id="boq-edit-ar" label={t("descriptionAr")}>
            <Input id="boq-edit-ar" value={editDescAr} onChange={(e) => setEditDescAr(e.target.value)} />
          </Field>
          <Field id="boq-edit-en" label={t("descriptionEn")}>
            <Input id="boq-edit-en" dir="ltr" value={editDescEn} onChange={(e) => setEditDescEn(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-3">
            <Field id="boq-edit-unit" label={t("unit")}>
              <Input id="boq-edit-unit" value={editUnitCode} onChange={(e) => setEditUnitCode(e.target.value)} />
            </Field>
            <Field id="boq-edit-qty" label={t("quantity")}>
              <Input id="boq-edit-qty" type="number" className="num" value={editQty} onChange={(e) => setEditQty(e.target.value)} />
            </Field>
            <Field id="boq-edit-rate" label={t("rate")}>
              <Input id="boq-edit-rate" type="number" className="num" value={editRate} onChange={(e) => setEditRate(e.target.value)} />
            </Field>
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="boq-edit-wp" label={t("workPackage")}>
              <Select id="boq-edit-wp" value={editWpId} onChange={(e) => setEditWpId(e.target.value)}>
                <option value="">—</option>
                {wpOptions.map((wp) => (
                  <option key={wp.id} value={wp.id}>{wp.code ?? wp.id}</option>
                ))}
              </Select>
            </Field>
            <Field id="boq-edit-cc" label={t("costCode")}>
              <Select id="boq-edit-cc" value={editCcId} onChange={(e) => setEditCcId(e.target.value)}>
                <option value="">—</option>
                {ccOptions.map((cc) => (
                  <option key={cc.id} value={cc.id}>{cc.code ?? cc.id}</option>
                ))}
              </Select>
            </Field>
          </div>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={importOpen}
        onOpenChange={(open) => { setImportOpen(open); if (!open) resetImport(); }}
        title={t("importBoqTitle")}
        confirmLabel={importBatchId ? t("commitBoqImport") : t("uploadBoqFile")}
        cancelLabel={tCommon("cancel")}
        loading={uploadImportMutation.isPending || commitImportMutation.isPending}
        disabled={importBatchId ? false : !importFile}
        onConfirm={() => {
          if (importBatchId) {
            commitImportMutation.mutate(importBatchId);
          } else if (importFile) {
            uploadImportMutation.mutate(importFile);
          }
        }}
      >
        <div className="space-y-3">
          {importError ? <InfoBanner tone="danger">{importError}</InfoBanner> : null}
          <Field id="boq-import-file" label={t("boqImportFileLabel")}>
            <Input
              id="boq-import-file"
              type="file"
              accept=".xlsx,.xls,.csv"
              onChange={(e) => {
                setImportFile(e.target.files?.[0] ?? null);
                setImportBatchId(null);
                setImportPreview(null);
                setImportError(null);
              }}
            />
          </Field>
          {importBatchId ? (
            <div className="space-y-2 rounded-md border border-border p-3 text-caption">
              <p className="font-medium text-foreground">{t("boqImportPreviewReady")}</p>
              {previewRows != null ? (
                <p className="num text-muted-foreground">
                  {t("boqImportRowsCount", { count: previewRows })}
                </p>
              ) : null}
              {previewErrors.length > 0 ? (
                <InfoBanner tone="warn">
                  {t("boqImportIssuesCount", { count: previewErrors.length })}
                </InfoBanner>
              ) : null}
            </div>
          ) : null}
        </div>
      </ConfirmDialog>

      <div className="space-y-4">
        <div className="flex flex-wrap items-end gap-3">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="boq-search">{t("search")}</label>
            <div className="relative">
              <Search className="absolute start-2 top-2.5 h-4 w-4 text-muted-foreground" />
              <input id="boq-search" type="search" value={search} onChange={(e) => { setPage(1); setSearch(e.target.value); }} placeholder={t("searchPlaceholder")} className="h-9 rounded border ps-8 pe-2" />
            </div>
          </div>
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="boq-kind">{t("kind")}</label>
            <select id="boq-kind" className="h-9 rounded border px-2" value={kindFilter} onChange={(e) => setKindFilter(e.target.value)}>
              <option value="">{t("allKinds")}</option>
              {kinds.map((kind) => <option key={kind} value={kind}>{kind}</option>)}
            </select>
          </div>
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="boq-mode">{t("view")}</label>
            <select id="boq-mode" className="h-9 rounded border px-2" value={mode} onChange={(e) => setMode(e.target.value as "flat" | "tree")}>
              <option value="flat">{t("flatView")}</option>
              <option value="tree">{t("treeView")}</option>
            </select>
          </div>
        </div>

        {isLoading ? (
          <div className="space-y-2" role="status" aria-live="polite">{[0, 1, 2].map((i) => <Card key={i} className="h-20 animate-pulse" />)}</div>
        ) : isError ? (
          <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
            <div className="flex items-center gap-2 text-ui text-danger-900">
              <AlertTriangle className="h-4 w-4" />
              <span role="alert">{tErrors(resolveErrorKey(error))}</span>
            </div>
          </Card>
        ) : rows.length === 0 ? (
          <EmptyState icon={<Inbox className="h-6 w-6" />} title={t("noBoq")} description={t("noBoqBody")} />
        ) : (
          <Card className="overflow-hidden">
            {mode === "flat" && totalCount > 0 ? (
              <div className="flex items-center justify-between gap-3 border-b border-border px-4 py-2 text-caption text-muted-foreground">
                <span>{t("pageOfTotal", { page, totalPages, total: totalCount })}</span>
                <div className="flex gap-2">
                  <Button size="sm" variant="outline" disabled={page <= 1} onClick={() => setPage((p) => Math.max(1, p - 1))}>{t("previousPage")}</Button>
                  <Button size="sm" variant="outline" disabled={page >= totalPages} onClick={() => setPage((p) => Math.min(totalPages, p + 1))}>{t("nextPage")}</Button>
                </div>
              </div>
            ) : null}
            <div className="overflow-x-auto">
              <table className="w-full min-w-[1100px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("itemNo")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("description")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("kind")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("unit")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("quantity")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("rate")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("amount")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("workPackage")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("costCode")}</th>
                    {canManageBoq ? (
                      <th scope="col" className="px-4 py-2.5 text-end font-medium">{t("actions")}</th>
                    ) : null}
                  </tr>
                </thead>
                <tbody>
                  {rows.map(({ item, depth }) => (
                    <tr key={item.id} className="border-b border-border last:border-0">
                      <td className="px-4 py-3 font-medium text-foreground" style={{ paddingInlineStart: `${1 + depth}rem` }}>{item.itemNo}</td>
                      <td className="px-4 py-3 text-muted-foreground">{descriptionFor(item)}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.kind}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.unitCode ?? "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{formatNumber(item.currentQty, { locale, numerals })}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.currentRate !== null ? formatNumber(item.currentRate, { locale, numerals }) : "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.currentAmount !== null ? formatNumber(item.currentAmount, { locale, numerals }) : "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.workPackageId ? (wpNameById.get(item.workPackageId) ?? item.workPackageId.slice(0, 8)) : "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.costCodeId ? (ccNameById.get(item.costCodeId) ?? item.costCodeId.slice(0, 8)) : "—"}</td>
                      {canManageBoq ? (
                        <td className="px-4 py-3 text-end">
                          <div className="inline-flex items-center gap-1">
                            <Button
                              size="sm"
                              variant="ghost"
                              aria-label={t("editBoqItem")}
                              onClick={() => openEdit(item)}
                            >
                              <Pencil className="size-4 text-muted-foreground" aria-hidden />
                            </Button>
                            <Button
                              size="sm"
                              variant="ghost"
                              aria-label={t("actions")}
                              disabled={deleteMutation.isPending}
                              onClick={() => deleteMutation.mutate(item.id)}
                            >
                              <Trash2 className="size-4 text-danger-700" aria-hidden />
                            </Button>
                          </div>
                        </td>
                      ) : null}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        )}
      </div>
    </>
  );
}
