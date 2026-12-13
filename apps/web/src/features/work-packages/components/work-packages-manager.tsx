"use client";

import { useMemo, useState, type FormEvent } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Layers, Package, Plus, SearchX } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { Drawer } from "@/components/ui/drawer";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { ResponsibleUserSelect } from "./responsible-user-select";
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

const STATUS_OPTIONS = ["planned", "active", "on_hold", "completed", "archived"] as const;

type Panel = "create" | "template" | "bulk" | "edit" | "hold" | "costs" | null;

function statusTone(status: string): "ok" | "warn" | "danger" | "neutral" | "primary" {
  switch (status.toLowerCase()) {
    case "active":
      return "ok";
    case "on_hold":
      return "warn";
    case "completed":
      return "primary";
    default:
      return "neutral";
  }
}

export function WorkPackagesManager({ projectId }: { projectId: string }) {
  const locale = useLocale();
  const isAr = locale === "ar";
  const t = useTranslations("workPackages");
  const tCommon = useTranslations("common");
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

  const [panel, setPanel] = useState<Panel>(null);
  const [editing, setEditing] = useState<WorkPackageItem | null>(null);
  const [editNameAr, setEditNameAr] = useState("");
  const [editNameEn, setEditNameEn] = useState("");
  const [editDefaultUnit, setEditDefaultUnit] = useState("");
  const [editResponsibleUser, setEditResponsibleUser] = useState("");
  const [editResponsibleTouched, setEditResponsibleTouched] = useState(false);
  const [holdReason, setHoldReason] = useState("");
  const [holdingId, setHoldingId] = useState<string | null>(null);

  const items = useMemo(() => wpQuery.data?.data?.items ?? [], [wpQuery.data]);
  const trades = useMemo(() => tradesQuery.data?.data ?? [], [tradesQuery.data]);
  const templates = templatesQuery.data?.data ?? [];
  const costCodes = costCodesQuery.data?.data ?? [];
  const zones = zonesQuery.data?.data ?? [];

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

  // list filters
  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("all");

  const searchTerm = search.trim().toLowerCase();

  const tradeName = useMemo(() => {
    const map = new Map(
      trades.map((trade) => [trade.id, isAr ? trade.nameAr : trade.nameEn || trade.nameAr]),
    );
    return (id: string) => map.get(id) ?? "—";
  }, [trades, isAr]);

  const filteredItems = useMemo(() => {
    return items.filter((wp) => {
      const matchesStatus = statusFilter === "all" || wp.status === statusFilter;
      if (!matchesStatus) return false;
      if (!searchTerm) return true;
      return `${wp.code} ${wp.nameAr} ${wp.nameEn ?? ""}`.toLowerCase().includes(searchTerm);
    });
  }, [items, statusFilter, searchTerm]);

  const closePanel = () => setPanel(null);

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
    closePanel();
  }

  async function handleApplyTemplate() {
    if (!templateId) return;
    await applyTemplate.mutateAsync({
      templateId,
      options: {
        includeOptionalTrades: includeOptional,
        zoneIds: selectedZones.length ? selectedZones : undefined,
        tradeIds: selectedTrades.length ? selectedTrades : undefined,
        zoneTypes: zoneTypes.trim()
          ? zoneTypes.split(",").map((s) => s.trim()).filter(Boolean)
          : undefined,
      },
    } as never);
    closePanel();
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
    closePanel();
  }

  const renderActions = (wp: WorkPackageItem, alignEnd: boolean) => {
    if (!canManage) return null;
    return (
      <div
        className={
          alignEnd
            ? "flex flex-wrap items-center justify-end gap-2"
            : "flex flex-wrap items-center gap-2"
        }
      >
        <Button
          size="sm"
          variant="outline"
          onClick={() => {
            setEditing(wp);
            setEditNameAr(wp.nameAr);
            setEditNameEn(wp.nameEn);
            setEditDefaultUnit("");
            setEditResponsibleUser("");
            setEditResponsibleTouched(false);
            setPanel("edit");
          }}
        >
          {t("edit")}
        </Button>
        {wp.status === "planned" ? (
          <Button
            size="sm"
            onClick={() => activateWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })}
            disabled={activateWp.isPending}
          >
            {t("activate")}
          </Button>
        ) : null}
        {wp.status === "active" ? (
          <>
            <Button
              size="sm"
              variant="outline"
              onClick={() => {
                setHoldingId(wp.id);
                setHoldReason("");
                setPanel("hold");
              }}
            >
              {t("hold")}
            </Button>
            <Button
              size="sm"
              onClick={() => completeWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })}
              disabled={completeWp.isPending}
            >
              {t("complete")}
            </Button>
          </>
        ) : null}
        {wp.status === "on_hold" ? (
          <Button
            size="sm"
            onClick={() => resumeWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })}
            disabled={resumeWp.isPending}
          >
            {t("resume")}
          </Button>
        ) : null}
        {wp.status === "completed" ? (
          <Button
            size="sm"
            variant="outline"
            onClick={() => reopenWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })}
            disabled={reopenWp.isPending}
          >
            {t("reopen")}
          </Button>
        ) : null}
        {wp.status !== "archived" ? (
          <Button
            size="sm"
            variant="outline"
            onClick={() => archiveWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })}
            disabled={archiveWp.isPending}
          >
            {t("archive")}
          </Button>
        ) : (
          <Button
            size="sm"
            variant="outline"
            onClick={() => unarchiveWp.mutate({ id: wp.id, ifMatch: String(wp.rowVersion) })}
            disabled={unarchiveWp.isPending}
          >
            {t("unarchive")}
          </Button>
        )}
      </div>
    );
  };

  const columns: DataTableColumn<WorkPackageItem>[] = [
    {
      key: "package",
      header: t("colPackage"),
      render: (wp) => (
        <div className="min-w-0">
          <div className="truncate font-medium text-foreground">
            {isAr ? wp.nameAr : wp.nameEn || wp.nameAr}
          </div>
          <div className="num font-mono text-caption text-muted-foreground">{wp.code}</div>
        </div>
      ),
    },
    {
      key: "trade",
      header: t("colTrade"),
      render: (wp) => <span className="text-caption">{tradeName(wp.tradeId)}</span>,
    },
    {
      key: "progressMethod",
      header: t("colProgressMethod"),
      render: (wp) => (
        <span className="text-caption text-muted-foreground">
          {wp.progressMethod ? t(wp.progressMethod as "quantity") : "—"}
        </span>
      ),
    },
    {
      key: "status",
      header: t("colStatus"),
      render: (wp) => (
        <StatusChip tone={statusTone(wp.status)}>
          {t(`status.${wp.status}` as "status.planned")}
        </StatusChip>
      ),
    },
    {
      key: "actions",
      header: t("colActions"),
      align: "end",
      render: (wp) => renderActions(wp, true),
    },
  ];

  return (
    <div className="space-y-6">
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          canManage || canApply ? (
            <>
              {canApply ? (
                <Button variant="outline" onClick={() => setPanel("template")}>
                  <Layers className="size-4" aria-hidden />
                  <span>{t("applyTemplate")}</span>
                </Button>
              ) : null}
              {canManage ? (
                <Button variant="outline" onClick={() => setPanel("bulk")}>
                  {t("bulkCreate")}
                </Button>
              ) : null}
              {canManage ? (
                <Button variant="outline" onClick={() => setPanel("costs")}>
                  {t("assignCostCodes")}
                </Button>
              ) : null}
              {canManage ? (
                <Button onClick={() => setPanel("create")}>
                  <Plus className="size-4" aria-hidden />
                  <span>{t("createWorkPackage")}</span>
                </Button>
              ) : null}
            </>
          ) : null
        }
      />

      <Card className="flex flex-col gap-3 p-4 sm:flex-row sm:items-end">
        <Field id="wp-search" label={t("searchLabel")} className="flex-1">
          <Input
            id="wp-search"
            type="search"
            placeholder={t("searchPlaceholder")}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
        </Field>
        <Field id="wp-status-filter" label={t("filterStatus")} className="sm:w-48">
          <Select
            id="wp-status-filter"
            value={statusFilter}
            onChange={(e) => setStatusFilter(e.target.value)}
          >
            <option value="all">{t("allStatuses")}</option>
            {STATUS_OPTIONS.map((status) => (
              <option key={status} value={status}>
                {t(`status.${status}` as "status.planned")}
              </option>
            ))}
          </Select>
        </Field>
        <p className="text-caption text-muted-foreground sm:pb-2.5" aria-live="polite">
          {t("showingCount", { shown: filteredItems.length, total: items.length })}
        </p>
      </Card>

      {wpQuery.isLoading ? (
        <div className="space-y-3 md:hidden">
          {Array.from({ length: 3 }).map((_, index) => (
            <Card key={index} className="h-28 animate-pulse" />
          ))}
        </div>
      ) : null}

      {!wpQuery.isLoading && items.length === 0 ? (
        <EmptyState
          icon={<Package className="size-8" aria-hidden />}
          title={t("noWorkPackages")}
          description={t("emptyDescription")}
        />
      ) : null}

      {!wpQuery.isLoading && items.length > 0 && filteredItems.length === 0 ? (
        <EmptyState
          icon={<SearchX className="size-8" aria-hidden />}
          title={t("noMatchesTitle")}
          description={t("noMatchesDescription")}
          action={
            <Button
              variant="outline"
              onClick={() => {
                setSearch("");
                setStatusFilter("all");
              }}
            >
              {t("clearFilters")}
            </Button>
          }
        />
      ) : null}

      {!wpQuery.isLoading && filteredItems.length > 0 ? (
        <>
          <div className="space-y-3 md:hidden">
            {filteredItems.map((wp) => (
              <Card key={wp.id} className="space-y-3 p-4">
                <div className="flex items-start justify-between gap-3">
                  <div className="min-w-0">
                    <div className="font-medium text-foreground">
                      {isAr ? wp.nameAr : wp.nameEn || wp.nameAr}
                    </div>
                    <div className="num font-mono text-caption text-muted-foreground">
                      {wp.code}
                    </div>
                  </div>
                  <StatusChip tone={statusTone(wp.status)}>
                    {t(`status.${wp.status}` as "status.planned")}
                  </StatusChip>
                </div>
                <dl className="grid grid-cols-2 gap-2 text-caption">
                  <div>
                    <dt className="text-muted-foreground">{t("colTrade")}</dt>
                    <dd className="text-foreground">{tradeName(wp.tradeId)}</dd>
                  </div>
                  <div>
                    <dt className="text-muted-foreground">{t("colProgressMethod")}</dt>
                    <dd className="text-foreground">
                      {wp.progressMethod ? t(wp.progressMethod as "quantity") : "—"}
                    </dd>
                  </div>
                </dl>
                {renderActions(wp, false)}
              </Card>
            ))}
          </div>

          <div className="hidden md:block">
            <DataTable
              columns={columns}
              rows={filteredItems}
              getRowKey={(wp) => wp.id}
              caption={t("colPackage")}
            />
          </div>
        </>
      ) : null}

      <Drawer
        open={panel === "create"}
        onOpenChange={(open) => (open ? setPanel("create") : closePanel())}
        title={t("createWorkPackage")}
        closeLabel={tCommon("cancel")}
        size="lg"
        footer={
          <>
            <Button variant="outline" onClick={closePanel}>
              {t("cancel")}
            </Button>
            <Button type="submit" form="wp-create-form" disabled={createWp.isPending}>
              {t("add")}
            </Button>
          </>
        }
      >
        <form id="wp-create-form" onSubmit={handleCreate} className="space-y-4">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Field id="wp-name-ar" label={t("nameArabic")} required>
              <Input
                id="wp-name-ar"
                required
                value={nameAr}
                onChange={(e) => setNameAr(e.target.value)}
              />
            </Field>
            <Field id="wp-name-en" label={t("nameEnglish")}>
              <Input
                id="wp-name-en"
                value={nameEn}
                onChange={(e) => setNameEn(e.target.value)}
              />
            </Field>
            <Field id="wp-trade" label={t("trade")} required>
              <Select
                id="wp-trade"
                required
                value={tradeId}
                onChange={(e) => setTradeId(e.target.value)}
              >
                <option value="">{t("select")}</option>
                {trades.map((trade) => (
                  <option key={trade.id} value={trade.id}>
                    {isAr ? trade.nameAr : trade.nameEn || trade.nameAr}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="wp-zone" label={t("zone")}>
              <Select id="wp-zone" value={zoneId} onChange={(e) => setZoneId(e.target.value)}>
                <option value="">{t("none")}</option>
                {zones.map((zone) => (
                  <option key={zone.id} value={zone.id}>
                    {isAr ? zone.nameAr : zone.nameEn || zone.nameAr}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="wp-parent" label={t("parent")}>
              <Select id="wp-parent" value={parentId} onChange={(e) => setParentId(e.target.value)}>
                <option value="">{t("none")}</option>
                {items.map((wp) => (
                  <option key={wp.id} value={wp.id}>
                    {isAr ? wp.nameAr : wp.nameEn || wp.nameAr}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="wp-progress" label={t("progressMethod")}>
              <Select
                id="wp-progress"
                value={progressMethod}
                onChange={(e) => setProgressMethod(e.target.value)}
              >
                <option value="quantity">{t("quantity")}</option>
                <option value="stage">{t("stage")}</option>
                <option value="milestone">{t("milestone")}</option>
              </Select>
            </Field>
            <Field id="wp-unit" label={t("unit")}>
              <Input
                id="wp-unit"
                value={defaultUnitCode}
                onChange={(e) => setDefaultUnitCode(e.target.value)}
              />
            </Field>
            <Field id="wp-responsible" label={t("responsibleUser")}>
              <ResponsibleUserSelect
                id="wp-responsible"
                projectId={projectId}
                value={responsibleUserId}
                onChange={setResponsibleUserId}
              />
            </Field>
          </div>
          <label className="flex items-center gap-2 text-ui text-foreground">
            <input
              type="checkbox"
              checked={isTimeRelated}
              onChange={(e) => setIsTimeRelated(e.target.checked)}
              className="size-4 accent-primary"
            />
            <span>{t("timeRelated")}</span>
          </label>
        </form>
      </Drawer>

      <Drawer
        open={panel === "template"}
        onOpenChange={(open) => (open ? setPanel("template") : closePanel())}
        title={t("applyTemplate")}
        closeLabel={tCommon("cancel")}
        size="lg"
        footer={
          <>
            <Button variant="outline" onClick={closePanel}>
              {t("cancel")}
            </Button>
            <Button onClick={handleApplyTemplate} disabled={!templateId || applyTemplate.isPending}>
              {t("apply")}
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <Field id="wp-template" label={t("template")}>
            <Select
              id="wp-template"
              value={templateId}
              onChange={(e) => setTemplateId(e.target.value)}
            >
              <option value="">{t("selectTemplate")}</option>
              {templates.map((tpl) => (
                <option key={tpl.id} value={tpl.id}>
                  {isAr ? tpl.nameAr ?? tpl.nameEn : tpl.nameEn ?? tpl.nameAr}{" "}
                  {tpl.projectType ? `(${tpl.projectType})` : ""}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="wp-zone-types" label={t("zoneTypes")}>
            <Input
              id="wp-zone-types"
              value={zoneTypes}
              onChange={(e) => setZoneTypes(e.target.value)}
              placeholder="area,building"
            />
          </Field>
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Field id="wp-zones" label={t("zones")}>
              <Select
                id="wp-zones"
                multiple
                value={selectedZones}
                onChange={(e) =>
                  setSelectedZones(Array.from(e.target.selectedOptions, (o) => o.value))
                }
                className="h-40 py-1.5"
              >
                {zones.map((zone) => (
                  <option key={zone.id} value={zone.id}>
                    {isAr ? zone.nameAr : zone.nameEn || zone.nameAr}
                  </option>
                ))}
              </Select>
            </Field>
            <Field id="wp-trades" label={t("trades")}>
              <Select
                id="wp-trades"
                multiple
                value={selectedTrades}
                onChange={(e) =>
                  setSelectedTrades(Array.from(e.target.selectedOptions, (o) => o.value))
                }
                className="h-40 py-1.5"
              >
                {trades.map((trade) => (
                  <option key={trade.id} value={trade.id}>
                    {isAr ? trade.nameAr : trade.nameEn || trade.nameAr}
                  </option>
                ))}
              </Select>
            </Field>
          </div>
          <label className="flex items-center gap-2 text-ui text-foreground">
            <input
              type="checkbox"
              checked={includeOptional}
              onChange={(e) => setIncludeOptional(e.target.checked)}
              className="size-4 accent-primary"
            />
            <span>{t("includeOptional")}</span>
          </label>
          {templatesQuery.isLoading ? (
            <p className="text-caption text-muted-foreground">{t("loading")}</p>
          ) : null}
          {templateId && previewQuery.data?.data ? (
            <div className="space-y-2 rounded-md border border-border bg-sand-100/50 p-3">
              <div className="text-h3 text-foreground">{t("templatePreview")}</div>
              <div className="text-caption text-muted-foreground">
                {(isAr ? previewQuery.data.data.nameAr : previewQuery.data.data.nameEn) ?? ""}
                {previewQuery.data.data.descriptionAr || previewQuery.data.data.descriptionEn
                  ? ` · ${isAr ? previewQuery.data.data.descriptionAr : previewQuery.data.data.descriptionEn}`
                  : ""}
              </div>
              <ul className="space-y-1 text-ui">
                {(previewQuery.data.data.items ?? []).map((it) => (
                  <li key={it.id} className="flex items-center justify-between gap-2">
                    <span>
                      {isAr ? it.tradeNameAr : it.tradeNameEn}{" "}
                      <span className="num font-mono text-caption text-muted-foreground">
                        ({it.tradeCode})
                      </span>
                    </span>
                    <span className="text-caption text-muted-foreground">
                      {it.scope} · {it.costCodeMode}
                    </span>
                  </li>
                ))}
              </ul>
            </div>
          ) : null}
        </div>
      </Drawer>

      <Drawer
        open={panel === "bulk"}
        onOpenChange={(open) => (open ? setPanel("bulk") : closePanel())}
        title={t("bulkCreate")}
        closeLabel={tCommon("cancel")}
        size="md"
        footer={
          <>
            <Button variant="outline" onClick={closePanel}>
              {t("cancel")}
            </Button>
            <Button
              onClick={async () => {
                const names = bulkNames.split("\n").map((s) => s.trim()).filter(Boolean);
                if (!bulkTradeId || names.length === 0) return;
                await bulkCreateWp.mutateAsync({
                  items: names.map((n) => ({
                    projectId,
                    tradeId: bulkTradeId,
                    nameAr: n,
                    nameEn: n,
                    progressMethod: "quantity",
                    isTimeRelated: false,
                  })),
                } as never);
                setBulkNames("");
                setBulkTradeId("");
                closePanel();
              }}
              disabled={!bulkTradeId || bulkCreateWp.isPending}
            >
              {t("bulkAdd")}
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <Field id="wp-bulk-names" label={t("namesOnePerLine")}>
            <Textarea
              id="wp-bulk-names"
              value={bulkNames}
              onChange={(e) => setBulkNames(e.target.value)}
              rows={6}
            />
          </Field>
          <Field id="wp-bulk-trade" label={t("trade")} required>
            <Select
              id="wp-bulk-trade"
              value={bulkTradeId}
              onChange={(e) => setBulkTradeId(e.target.value)}
            >
              <option value="">{t("select")}</option>
              {trades.map((trade) => (
                <option key={trade.id} value={trade.id}>
                  {isAr ? trade.nameAr : trade.nameEn || trade.nameAr}
                </option>
              ))}
            </Select>
          </Field>
        </div>
      </Drawer>

      <Drawer
        open={panel === "edit" && Boolean(editing)}
        onOpenChange={(open) => (open ? setPanel("edit") : closePanel())}
        title={t("editWorkPackage")}
        closeLabel={tCommon("cancel")}
        size="lg"
        footer={
          <>
            <Button variant="outline" onClick={closePanel}>
              {t("cancel")}
            </Button>
            <Button type="submit" form="wp-edit-form" disabled={updateWp.isPending}>
              {t("save")}
            </Button>
          </>
        }
      >
        <form
          id="wp-edit-form"
          onSubmit={async (e) => {
            e.preventDefault();
            if (!editing) return;
            await updateWp.mutateAsync({
              id: editing.id,
              body: {
                nameAr: editNameAr.trim() || null,
                nameEn: editNameEn.trim() || null,
                defaultUnitCode: editDefaultUnit.trim() || null,
                // PATCH: send the picker value only when the user changed it, so an
                // untouched field does not clear an existing assignment.
                ...(editResponsibleTouched
                  ? { responsibleUserId: editResponsibleUser || null }
                  : {}),
              } as never,
              ifMatch: String(editing.rowVersion),
            });
            closePanel();
          }}
          className="space-y-4"
        >
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
            <Field id="wp-edit-ar" label={t("nameArabic")} required>
              <Input
                id="wp-edit-ar"
                value={editNameAr}
                onChange={(e) => setEditNameAr(e.target.value)}
              />
            </Field>
            <Field id="wp-edit-en" label={t("nameEnglish")}>
              <Input
                id="wp-edit-en"
                value={editNameEn}
                onChange={(e) => setEditNameEn(e.target.value)}
              />
            </Field>
            <Field id="wp-edit-unit" label={t("defaultUnit")}>
              <Input
                id="wp-edit-unit"
                value={editDefaultUnit}
                onChange={(e) => setEditDefaultUnit(e.target.value)}
              />
            </Field>
            <Field id="wp-edit-responsible" label={t("responsibleUser")}>
              <ResponsibleUserSelect
                id="wp-edit-responsible"
                projectId={projectId}
                value={editResponsibleUser}
                onChange={(userId) => {
                  setEditResponsibleUser(userId);
                  setEditResponsibleTouched(true);
                }}
              />
            </Field>
          </div>
        </form>
      </Drawer>

      <Drawer
        open={panel === "hold" && Boolean(holdingId)}
        onOpenChange={(open) => (open ? setPanel("hold") : closePanel())}
        title={t("holdWorkPackage")}
        closeLabel={tCommon("cancel")}
        size="md"
        footer={
          <>
            <Button variant="outline" onClick={closePanel}>
              {t("cancel")}
            </Button>
            <Button
              onClick={async () => {
                const wp = items.find((x) => x.id === holdingId);
                if (!wp) return;
                await holdWp.mutateAsync({
                  id: wp.id,
                  body: { reason: holdReason },
                  ifMatch: String(wp.rowVersion),
                });
                setHoldingId(null);
                setHoldReason("");
                closePanel();
              }}
              disabled={holdWp.isPending}
            >
              {t("hold")}
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <Field id="wp-hold-reason" label={t("reason")}>
            <Input
              id="wp-hold-reason"
              value={holdReason}
              onChange={(e) => setHoldReason(e.target.value)}
            />
          </Field>
        </div>
      </Drawer>

      <Drawer
        open={panel === "costs"}
        onOpenChange={(open) => (open ? setPanel("costs") : closePanel())}
        title={t("assignCostCodes")}
        closeLabel={tCommon("cancel")}
        size="lg"
        footer={
          <>
            <Button variant="outline" onClick={closePanel}>
              {t("cancel")}
            </Button>
            <Button
              onClick={handleAssignCostCodes}
              disabled={!selectedWp || selectedCostCodes.length === 0 || setCostCodes.isPending}
            >
              {t("assign")}
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <Field id="wp-cost-wp" label={t("workPackage")} required>
            <Select
              id="wp-cost-wp"
              value={selectedWp}
              onChange={(e) => setSelectedWp(e.target.value)}
            >
              <option value="">{t("select")}</option>
              {items.map((wp) => (
                <option key={wp.id} value={wp.id}>
                  {isAr ? wp.nameAr : wp.nameEn || wp.nameAr}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="wp-cost-codes" label={t("costCodes")}>
            <Select
              id="wp-cost-codes"
              multiple
              value={selectedCostCodes}
              onChange={(e) =>
                setSelectedCostCodes(Array.from(e.target.selectedOptions, (o) => o.value))
              }
              className="h-40 py-1.5"
            >
              {costCodes.map((c) => (
                <option key={c.id} value={c.id}>
                  {c.code} · {isAr ? c.nameAr : c.nameEn}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="wp-cost-default" label={t("default")}>
            <Select
              id="wp-cost-default"
              value={defaultCostCode}
              onChange={(e) => setDefaultCostCode(e.target.value)}
            >
              <option value="">{t("none")}</option>
              {selectedCostCodes.map((id) => {
                const c = costCodes.find((x) => x.id === id);
                return c ? (
                  <option key={id} value={id}>
                    {c.code}
                  </option>
                ) : null;
              })}
            </Select>
          </Field>
        </div>
      </Drawer>
    </div>
  );
}
