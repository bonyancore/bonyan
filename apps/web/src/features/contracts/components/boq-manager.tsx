"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { AlertTriangle, Inbox, Search } from "lucide-react";

import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { useProjectWorkPackages } from "@/features/work-packages/queries";
import { useCostCodeTree } from "@/features/cost-codes/queries";
import { formatNumber } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { useContract } from "../queries";
import type { BoqItem, BoqTreeNode } from "../api";
import { useBoqItems, useBoqItemsPage, useBoqTree } from "../queries";

export function BoqManager({ contractId }: { contractId: string }) {
  const t = useTranslations("contracts");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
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

  const wpNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const wp of wpQuery.data?.data?.items ?? []) {
      map.set(wp.id, wp.code ?? wp.nameEn ?? wp.nameAr ?? wp.id);
    }
    return map;
  }, [wpQuery.data]);

  const ccNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const c of ccQuery.data?.data ?? []) {
      map.set(c.id, c.code ?? c.nameEn ?? c.nameAr ?? c.id);
    }
    return map;
  }, [ccQuery.data]);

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
          // still walk children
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

  return (
    <>
      <PageHeader
        title={t("boqTitle")}
        subtitle={contractQuery.data ? `${t("title")} ${contractQuery.data.contractNumber} · ${t("currentVersion")} ${contractQuery.data.currentVersionId ?? "—"}` : t("boqSubtitle")}
        breadcrumbs={[{ label: nav("home"), href: "/dashboard" }, { label: t("title"), href: "/contracts" }, { label: t("boqTitle") }]}
      />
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