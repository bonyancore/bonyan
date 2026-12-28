"use client";

import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useSearchParams } from "next/navigation";
import { useLocale, useTranslations } from "next-intl";
import { Calculator, Plus, Send, Trash2, XCircle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { useCan, useCanTenant } from "@/features/authorization/hooks/use-can";
import { PERMISSIONS } from "@/features/authorization";
import { useAllProjectWorkPackages } from "@/features/work-packages/queries";
import { listCostCodes } from "@/features/cost-codes/api";
import {
  useBudget,
  useBudgets,
  useCancelBudget,
  useCreateBudget,
  useCreateBudgetVersion,
  useRemoveBudgetLine,
  useReplaceBudgetLines,
  useSubmitBudget,
} from "../queries";
import { ApprovalBar } from "@/features/approvals/approval-bar";
import { CostNav } from "./cost-nav";
import { formatCurrency } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";

const UUID_PATTERN =
  /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export function BudgetsView() {
  const t = useTranslations("budgets");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();
  const canView = useCan(PERMISSIONS.COST_BUDGET_VIEW);
  const canCreate = useCan(PERMISSIONS.COST_BUDGET_CREATE);
  const canUpdate = useCan(PERMISSIONS.COST_BUDGET_UPDATE);
  const canSubmit = useCan(PERMISSIONS.COST_BUDGET_SUBMIT);
  const canCancel = useCan(PERMISSIONS.COST_BUDGET_CANCEL);
  const canViewWorkPackages = useCan("core.work_package.view");
  const canViewCostCodes = useCanTenant("core.cost_code.view");
  const { push } = useToast();
  const searchParams = useSearchParams();
  const budgetIdParam = searchParams?.get("budgetId")?.trim() ?? "";
  const isValidBudgetParam = UUID_PATTERN.test(budgetIdParam);
  const [selectionState, setSelectionState] = useState<{
    id: string | null;
    forProject: string | null;
    forParam: string;
  }>({ id: null, forProject: activeProjectId, forParam: budgetIdParam });
  const selectedId =
    selectionState.forProject === activeProjectId && selectionState.forParam === budgetIdParam
      ? selectionState.id
      : null;
  const setSelectedId = (id: string | null) =>
    setSelectionState({ id, forProject: activeProjectId, forParam: budgetIdParam });
  const [costCodeFilter, setCostCodeFilter] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);
  const [reviseOpen, setReviseOpen] = useState(false);
  const [changeReason, setChangeReason] = useState("");
  const [newLineWp, setNewLineWp] = useState("");
  const [newLineCc, setNewLineCc] = useState("");
  const [newLineMat, setNewLineMat] = useState("0");
  const [newLineLab, setNewLineLab] = useState("0");
  const [newLineSub, setNewLineSub] = useState("0");
  const [newLineEq, setNewLineEq] = useState("0");
  const [newLineOther, setNewLineOther] = useState("0");

  const budgetsQuery = useBudgets(activeProjectId ?? undefined);
  const budgets = useMemo(() => budgetsQuery.data ?? [], [budgetsQuery.data]);
  const deepLinkMatch = useMemo(
    () =>
      isValidBudgetParam ? budgets.find((b) => b.id === budgetIdParam) ?? null : null,
    [isValidBudgetParam, budgets, budgetIdParam],
  );
  const effectiveSelectedId = selectedId ?? deepLinkMatch?.id ?? null;
  const deepLinkNotFound =
    Boolean(budgetIdParam) &&
    !budgetsQuery.isLoading &&
    !budgetsQuery.isError &&
    !effectiveSelectedId &&
    (!isValidBudgetParam || !deepLinkMatch);
  const detailQuery = useBudget(effectiveSelectedId ?? undefined);
  const createMutation = useCreateBudget(activeProjectId ?? undefined);
  const versionMutation = useCreateBudgetVersion(activeProjectId ?? undefined);
  const replaceLinesMutation = useReplaceBudgetLines(activeProjectId ?? undefined);
  const removeLineMutation = useRemoveBudgetLine(activeProjectId ?? undefined);
  const submitMutation = useSubmitBudget(activeProjectId ?? undefined);
  const cancelMutation = useCancelBudget(activeProjectId ?? undefined);
  const workPackagesQuery = useAllProjectWorkPackages(activeProjectId ?? undefined, canViewWorkPackages);
  const costCodesQuery = useQuery({
    queryKey: ["tenant", user?.tenantId ?? "anonymous", "core", "cost-codes", "picker"],
    queryFn: ({ signal }) => listCostCodes(undefined, signal),
    enabled: Boolean(user?.tenantId && canViewCostCodes),
  });

  const workPackageLabels = useMemo(() => {
    const labels = new Map<string, string>();
    for (const wp of workPackagesQuery.data ?? []) {
      const name = locale === "ar" ? wp.nameAr : wp.nameEn || wp.nameAr;
      labels.set(wp.id, `${wp.code} — ${name}`);
    }
    return labels;
  }, [workPackagesQuery.data, locale]);

  const costCodeLabels = useMemo(() => {
    const labels = new Map<string, string>();
    for (const cc of costCodesQuery.data?.data ?? []) {
      const name = locale === "ar" ? cc.nameAr : cc.nameEn || cc.nameAr;
      labels.set(cc.id, `${cc.code} — ${name}`);
    }
    return labels;
  }, [costCodesQuery.data, locale]);

  if (!canView) {
    return (
      <>
        <CostNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }
  if (!activeProjectId) {
    return (
      <>
        <CostNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState
          icon={<Calculator className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  const hasDraft = budgets.some((b) => b.status === "draft");
  const detail = detailQuery.data;
  const filteredLines = detail
    ? costCodeFilter
      ? detail.lines.filter((l) => l.costCodeId === costCodeFilter)
      : detail.lines
    : [];

  return (
    <>
      <CostNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          canCreate && !hasDraft ? (
            <Button
              size="sm"
              disabled={createMutation.isPending}
              onClick={() => {
                setActionError(null);
                createMutation.mutate(undefined, {
                  onSuccess: (created) => {
                    setSelectedId(created.id);
                    push(t("createdOk"), "ok");
                  },
                  onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                });
              }}
            >
              <Plus className="h-4 w-4" aria-hidden />
              {t("createBudget")}
            </Button>
          ) : null
        }
      />

      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      {deepLinkNotFound ? <InfoBanner tone="warn">{t("selectBudget")}</InfoBanner> : null}

      {budgetsQuery.isLoading ? (
        <div className="space-y-2" role="status">
          {[0, 1, 2].map((i) => (
            <Card key={i} className="h-16 animate-pulse" />
          ))}
        </div>
      ) : budgetsQuery.isError ? (
        <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => budgetsQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(budgetsQuery.error))}</InfoBanner>
      ) : budgets.length === 0 ? (
        <EmptyState title={t("noBudgets")} />
      ) : (
        <div className="grid gap-4 lg:grid-cols-2">
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("version")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("current")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("total")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("lineCount")}</th>
                  </tr>
                </thead>
                <tbody>
                  {budgets.map((b) => (
                    <tr
                      key={b.id}
                      className={`cursor-pointer border-b border-border last:border-0 hover:bg-hover ${effectiveSelectedId === b.id ? "bg-hover" : ""}`}
                      onClick={() => setSelectedId(b.id)}
                    >
                      <td className="px-3 py-2">
                        {b.number ?? `v${b.version}`}
                      </td>
                      <td className="px-3 py-2">{b.status}</td>
                      <td className="px-3 py-2">{b.isCurrent ? t("yes") : t("no")}</td>
                      <td className="px-3 py-2"><span className="num">{b.totalAmount === null || b.totalAmount === undefined
                          ? "—"
                          : formatCurrency(b.totalAmount, b.currency, { locale, numerals })}</span></td>
                      <td className="px-3 py-2"><span className="num">{b.lineCount}</span></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>

          <Card className="space-y-3 p-5">
            {!effectiveSelectedId ? (
              <EmptyState icon={<Calculator className="h-6 w-6" />} title={t("selectBudget")} />
            ) : detailQuery.isLoading ? (
              <Card className="h-32 animate-pulse" />
            ) : detailQuery.isError ? (
              <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => detailQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(detailQuery.error))}</InfoBanner>
            ) : detail ? (
              <>
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <Overline>{t("detail")}</Overline>
                  <div className="flex flex-wrap gap-2">
                    {detail.approvalInstanceId ? (
                      <ApprovalBar
                        instanceId={detail.approvalInstanceId}
                        onDecided={() => void detailQuery.refetch()}
                      />
                    ) : null}
                    {canSubmit && detail.status === "draft" ? (
                      <Button
                        size="sm"
                        disabled={submitMutation.isPending || detail.lines.length === 0}
                        onClick={() => {
                          setActionError(null);
                          submitMutation.mutate(
                            { id: detail.id, ifMatch: `"${detail.rowVersion}"` },
                            {
                              onSuccess: () => push(t("submittedOk"), "ok"),
                              onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                            },
                          );
                        }}
                      >
                        <Send className="h-3.5 w-3.5" aria-hidden />
                        {t("submit")}
                      </Button>
                    ) : null}
                    {canCreate && detail.status === "approved" && !hasDraft ? (
                      <Button
                        size="sm"
                        variant="outline"
                        onClick={() => setReviseOpen((prev) => !prev)}
                      >
                        {t("createRevision")}
                      </Button>
                    ) : null}
                    {canCancel && (detail.status === "draft" || detail.status === "pending_approval") ? (
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={cancelMutation.isPending}
                        onClick={() => {
                          setActionError(null);
                          cancelMutation.mutate(
                            { id: detail.id, ifMatch: `"${detail.rowVersion}"` },
                            {
                              onSuccess: () => push(t("cancelledOk"), "ok"),
                              onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                            },
                          );
                        }}
                      >
                        <XCircle className="h-3.5 w-3.5" aria-hidden />
                        {t("cancelBudget")}
                      </Button>
                    ) : null}
                  </div>
                </div>

                <div className="grid grid-cols-2 gap-2 text-ui">
                  <span className="text-muted-foreground">{t("version")}</span>
                  <span>
                    {detail.number ?? `v${detail.version}`}
                  </span>
                  <span className="text-muted-foreground">{t("status")}</span>
                  <span>
                    <StatusChip tone={detail.status === "approved" ? "ok" : detail.status === "cancelled" ? "neutral" : "info"}>
                      {detail.status}
                    </StatusChip>
                  </span>
                  <span className="text-muted-foreground">{t("changeReason")}</span>
                  <span>{detail.changeReason ?? "—"}</span>
                </div>

                {reviseOpen ? (
                  <div className="flex flex-wrap items-end gap-2 rounded-md border border-border p-3">
                    <div className="min-w-[200px] flex-1">
                      <Field id="budget-change-reason" label={t("changeReason")}>
                        <Input
                          id="budget-change-reason"
                          value={changeReason}
                          onChange={(e) => setChangeReason(e.target.value)}
                        />
                      </Field>
                    </div>
                    <Button
                      size="sm"
                      disabled={!changeReason.trim() || versionMutation.isPending}
                      onClick={() => {
                        setActionError(null);
                        versionMutation.mutate(
                          { id: detail.id, changeReason: changeReason.trim() },
                          {
                            onSuccess: (created) => {
                              setReviseOpen(false);
                              setChangeReason("");
                              setSelectedId(created.id);
                              push(t("revisionCreatedOk"), "ok");
                            },
                            onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                          },
                        );
                      }}
                    >
                      {t("confirmRevision")}
                    </Button>
                  </div>
                ) : null}

                <div className="flex flex-wrap items-center justify-between gap-2">
                  <Select
                    className="h-8 w-56"
                    value={costCodeFilter}
                    onChange={(e) => setCostCodeFilter(e.target.value)}
                    aria-label={t("filterCostCode")}
                  >
                    <option value="">{t("allCostCodes")}</option>
                    {Array.from(costCodeLabels.entries()).map(([id, label]) => (
                      <option key={id} value={id}>
                        {label}
                      </option>
                    ))}
                  </Select>
                </div>

                <div className="overflow-x-auto">
                  <table className="w-full border-collapse text-ui">
                    <thead>
                      <tr className="border-b border-border text-start text-caption text-muted-foreground">
                        <th className="px-3 py-2 text-start font-medium">{t("workPackage")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("costCode")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("material")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("labour")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("subcontract")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("equipment")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("other")}</th>
                        <th className="px-3 py-2 text-start font-medium">{t("lineTotal")}</th>
                        {canUpdate && detail.status === "draft" ? (
                          <th className="px-2 py-2 text-end font-medium">{t("actions")}</th>
                        ) : null}
                      </tr>
                    </thead>
                    <tbody>
                      {filteredLines.map((line) => (
                        <tr key={line.id} className="border-b border-border last:border-0">
                          <td className="px-3 py-2 text-caption">
                            {workPackageLabels.get(line.workPackageId) ??
                              (workPackagesQuery.isLoading ? "…" : line.workPackageId)}
                          </td>
                          <td className="px-3 py-2 text-caption">
                            {costCodeLabels.get(line.costCodeId) ??
                              (costCodesQuery.isLoading ? "…" : line.costCodeId)}
                          </td>
                          {[line.material, line.labour, line.subcontract, line.equipment, line.other, line.totalAmount].map(
                            (amount, idx) => (
                              <td key={idx} className="px-3 py-2"><span className="num">{amount === null || amount === undefined
                                  ? "—"
                                  : formatCurrency(amount, detail.currency, { locale, numerals })}</span></td>
                            ),
                          )}
                          {canUpdate && detail.status === "draft" ? (
                            <td className="px-2 py-2 text-end">
                              <Button
                                size="sm"
                                variant="ghost"
                                disabled={removeLineMutation.isPending}
                                onClick={() => {
                                  setActionError(null);
                                  removeLineMutation.mutate(
                                    {
                                      id: detail.id,
                                      lineId: line.id,
                                      ifMatch: `"${detail.rowVersion}"`,
                                    },
                                    {
                                      onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                                    },
                                  );
                                }}
                                aria-label={t("removeLine")}
                              >
                                <Trash2 className="h-3.5 w-3.5" aria-hidden />
                              </Button>
                            </td>
                          ) : null}
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>

                {canUpdate && detail.status === "draft" ? (
                  <div className="space-y-2 border-t border-border pt-3">
                    <Overline>{t("addLine")}</Overline>
                    <div className="grid gap-2 sm:grid-cols-2">
                      <Select
                        className="h-8"
                        value={newLineWp}
                        onChange={(e) => setNewLineWp(e.target.value)}
                        aria-label={t("workPackage")}
                      >
                        <option value="">{t("selectWorkPackage")}</option>
                        {Array.from(workPackageLabels.entries()).map(([id, label]) => (
                          <option key={id} value={id}>
                            {label}
                          </option>
                        ))}
                      </Select>
                      <Select
                        className="h-8"
                        value={newLineCc}
                        onChange={(e) => setNewLineCc(e.target.value)}
                        aria-label={t("costCode")}
                      >
                        <option value="">{t("selectCostCode")}</option>
                        {Array.from(costCodeLabels.entries()).map(([id, label]) => (
                          <option key={id} value={id}>
                            {label}
                          </option>
                        ))}
                      </Select>
                    </div>
                    <div className="grid grid-cols-2 gap-2 sm:grid-cols-5">
                      <Input className="num h-8" type="number" min="0" step="any" value={newLineMat} onChange={(e) => setNewLineMat(e.target.value)} placeholder={t("material")} aria-label={t("material")} />
                      <Input className="num h-8" type="number" min="0" step="any" value={newLineLab} onChange={(e) => setNewLineLab(e.target.value)} placeholder={t("labour")} aria-label={t("labour")} />
                      <Input className="num h-8" type="number" min="0" step="any" value={newLineSub} onChange={(e) => setNewLineSub(e.target.value)} placeholder={t("subcontract")} aria-label={t("subcontract")} />
                      <Input className="num h-8" type="number" min="0" step="any" value={newLineEq} onChange={(e) => setNewLineEq(e.target.value)} placeholder={t("equipment")} aria-label={t("equipment")} />
                      <Input className="num h-8" type="number" min="0" step="any" value={newLineOther} onChange={(e) => setNewLineOther(e.target.value)} placeholder={t("other")} aria-label={t("other")} />
                    </div>
                    <div className="flex justify-end">
                      <Button
                        size="sm"
                        disabled={!newLineWp || !newLineCc || replaceLinesMutation.isPending}
                        onClick={() => {
                          setActionError(null);
                          const existing = detail.lines.map((l) => ({
                            workPackageId: l.workPackageId,
                            costCodeId: l.costCodeId,
                            material: l.material ?? 0,
                            labour: l.labour ?? 0,
                            subcontract: l.subcontract ?? 0,
                            equipment: l.equipment ?? 0,
                            other: l.other ?? 0,
                            budgetQty: l.budgetQty,
                            budgetUnitRate: l.budgetUnitRate,
                            unitCode: l.unitCode,
                          }));
                          replaceLinesMutation.mutate(
                            {
                              id: detail.id,
                              ifMatch: `"${detail.rowVersion}"`,
                              lines: [
                                ...existing,
                                {
                                  workPackageId: newLineWp,
                                  costCodeId: newLineCc,
                                  material: Number(newLineMat) || 0,
                                  labour: Number(newLineLab) || 0,
                                  subcontract: Number(newLineSub) || 0,
                                  equipment: Number(newLineEq) || 0,
                                  other: Number(newLineOther) || 0,
                                },
                              ],
                            },
                            {
                              onSuccess: () => {
                                setNewLineMat("0");
                                setNewLineLab("0");
                                setNewLineSub("0");
                                setNewLineEq("0");
                                setNewLineOther("0");
                                push(t("lineAddedOk"), "ok");
                              },
                              onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                            },
                          );
                        }}
                      >
                        <Plus className="h-3.5 w-3.5" aria-hidden />
                        {t("addLine")}
                      </Button>
                    </div>
                  </div>
                ) : null}
              </>
            ) : null}
          </Card>
        </div>
      )}
    </>
  );
}
