"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Boxes, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Drawer } from "@/components/ui/drawer";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  addMaterialAlias,
  approveMaterial,
  createMaterial,
  deactivateMaterial,
  mergeMaterial,
  reactivateMaterial,
  updateMaterial,
  type MaterialSummary,
} from "../api";
import { masterDataKeys } from "../keys";
import { useMaterials } from "../queries";

export function MaterialsView() {
  const t = useTranslations("masterDataMaterials");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const qc = useQueryClient();
  const { push } = useToast();

  const canView = useCan(PERMISSIONS.CORE_MATERIAL_VIEW);
  const canApprove = useCan(PERMISSIONS.CORE_MATERIAL_APPROVE);
  const canManage = useCan(PERMISSIONS.CORE_MATERIAL_MANAGE);

  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);

  const [createOpen, setCreateOpen] = useState(false);
  const [categoryId, setCategoryId] = useState("");
  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [baseUnitCode, setBaseUnitCode] = useState("PCS");

  const [editTarget, setEditTarget] = useState<MaterialSummary | null>(null);
  const [editNameAr, setEditNameAr] = useState("");
  const [editNameEn, setEditNameEn] = useState("");

  const [aliasTarget, setAliasTarget] = useState<MaterialSummary | null>(null);
  const [aliasText, setAliasText] = useState("");

  const [mergeTarget, setMergeTarget] = useState<MaterialSummary | null>(null);
  const [mergeToId, setMergeToId] = useState("");
  const [mergeReason, setMergeReason] = useState("");

  const query = useMaterials();

  const invalidate = () =>
    qc.invalidateQueries({ queryKey: masterDataKeys.materials(tenantId) });

  const createMutation = useMutation({
    mutationFn: () =>
      createMaterial({
        categoryId: categoryId.trim(),
        nameAr: nameAr.trim(),
        nameEn: nameEn.trim(),
        baseUnitCode: baseUnitCode.trim(),
      }),
    onSuccess: () => {
      setCreateOpen(false);
      setCategoryId("");
      setNameAr("");
      setNameEn("");
      invalidate();
      push(t("createdOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const updateMutation = useMutation({
    mutationFn: (m: MaterialSummary) =>
      updateMaterial(
        m.id,
        { nameAr: editNameAr.trim(), nameEn: editNameEn.trim() },
        `"${m.rowVersion}"`,
      ),
    onSuccess: () => {
      setEditTarget(null);
      invalidate();
      push(t("updatedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const aliasMutation = useMutation({
    mutationFn: (m: MaterialSummary) =>
      addMaterialAlias(m.id, { aliasText: aliasText.trim() }),
    onSuccess: () => {
      setAliasTarget(null);
      setAliasText("");
      push(t("aliasAddedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const mergeMutation = useMutation({
    mutationFn: (m: MaterialSummary) =>
      mergeMaterial(
        m.id,
        { targetMaterialId: mergeToId, reason: mergeReason.trim() },
        `"${m.rowVersion}"`,
      ),
    onSuccess: () => {
      setMergeTarget(null);
      setMergeToId("");
      setMergeReason("");
      invalidate();
      push(t("mergedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const approveMutation = useMutation({
    mutationFn: ({ id, rowVersion }: { id: string; rowVersion: number }) =>
      approveMaterial(id, `"${rowVersion}"`),
    onSuccess: () => {
      invalidate();
      push(t("approvedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const deactivateMutation = useMutation({
    mutationFn: ({ id, rowVersion }: { id: string; rowVersion: number }) =>
      deactivateMaterial(id, `"${rowVersion}"`),
    onSuccess: () => {
      invalidate();
      push(t("deactivatedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const reactivateMutation = useMutation({
    mutationFn: ({ id, rowVersion }: { id: string; rowVersion: number }) =>
      reactivateMaterial(id, `"${rowVersion}"`),
    onSuccess: () => {
      invalidate();
      push(t("reactivatedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const items = useMemo(() => {
    const raw = ((query.data as { data?: MaterialSummary[] } | undefined)?.data ?? []) as MaterialSummary[];
    const term = search.trim().toLowerCase();
    return raw.filter((m) => {
      if (statusFilter && m.status !== statusFilter) return false;
      if (!term) return true;
      return (
        m.code.toLowerCase().includes(term) ||
        m.nameEn.toLowerCase().includes(term) ||
        m.nameAr.toLowerCase().includes(term)
      );
    });
  }, [query.data, search, statusFilter]);

  if (!canView) {
    return (
      <>
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }

  return (
    <>
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          canManage ? (
            <Button size="sm" onClick={() => setCreateOpen(true)}>
              <Plus className="h-4 w-4" aria-hidden />
              {t("createMaterial")}
            </Button>
          ) : null
        }
      />

      <div className="space-y-4">
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

        <Card className="flex flex-wrap items-center gap-3 p-4">
          <Input
            className="h-9 min-w-[200px] flex-1"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t("searchPlaceholder")}
            aria-label={t("searchPlaceholder")}
          />
          <Select
            className="h-9 w-44"
            value={statusFilter}
            onChange={(e) => setStatusFilter(e.target.value)}
            aria-label={t("status")}
          >
            <option value="">{t("allStatuses")}</option>
            <option value="draft">{t("statusDraft")}</option>
            <option value="active">{t("statusActive")}</option>
            <option value="inactive">{t("statusInactive")}</option>
          </Select>
        </Card>

        {query.isLoading ? (
          <Card className="h-44 animate-pulse" />
        ) : query.isError ? (
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => query.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(query.error))}</InfoBanner>
        ) : items.length === 0 ? (
          <EmptyState icon={<Boxes className="h-6 w-6" />} title={t("emptyTitle")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("code")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("name")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("baseUnit")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    <th className="px-3 py-2 text-end font-medium">{t("actions")}</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map((m) => (
                    <tr key={m.id} className="border-b border-border/60 last:border-0">
                      <td className="px-3 py-2 font-medium text-foreground"><span className="num">{m.code}</span></td>
                      <td className="px-3 py-2 text-foreground">
                        {locale === "ar" ? m.nameAr || m.nameEn : m.nameEn || m.nameAr}
                      </td>
                      <td className="px-3 py-2 text-muted-foreground">{m.baseUnitCode}</td>
                      <td className="px-3 py-2">
                        <StatusChip
                          tone={
                            m.status === "active"
                              ? "ok"
                              : m.status === "inactive"
                                ? "neutral"
                                : "info"
                          }
                        >
                          {m.status}
                        </StatusChip>
                      </td>
                      <td className="px-3 py-2 text-end">
                        <div className="flex flex-wrap justify-end gap-2">
                          {canManage ? (
                            <>
                              <Button
                                size="sm"
                                variant="outline"
                                onClick={() => {
                                  setEditNameAr(m.nameAr);
                                  setEditNameEn(m.nameEn);
                                  setEditTarget(m);
                                }}
                              >
                                {t("editMaterial")}
                              </Button>
                              <Button
                                size="sm"
                                variant="ghost"
                                onClick={() => {
                                  setAliasText("");
                                  setAliasTarget(m);
                                }}
                              >
                                {t("addAlias")}
                              </Button>
                              <Button
                                size="sm"
                                variant="ghost"
                                onClick={() => {
                                  setMergeToId("");
                                  setMergeReason("");
                                  setMergeTarget(m);
                                }}
                              >
                                {t("merge")}
                              </Button>
                            </>
                          ) : null}
                          {canApprove && m.status === "draft" ? (
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={approveMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                approveMutation.mutate({ id: m.id, rowVersion: m.rowVersion });
                              }}
                            >
                              {t("approve")}
                            </Button>
                          ) : null}
                          {canManage && m.status === "active" ? (
                            <Button
                              size="sm"
                              variant="ghost"
                              disabled={deactivateMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                deactivateMutation.mutate({ id: m.id, rowVersion: m.rowVersion });
                              }}
                            >
                              {t("deactivate")}
                            </Button>
                          ) : null}
                          {canManage && m.status === "inactive" ? (
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={reactivateMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                reactivateMutation.mutate({ id: m.id, rowVersion: m.rowVersion });
                              }}
                            >
                              {t("reactivate")}
                            </Button>
                          ) : null}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        )}
      </div>

      <Drawer
        open={createOpen}
        onOpenChange={setCreateOpen}
        title={t("createMaterial")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={() => setCreateOpen(false)}>
              {tCommon("cancel")}
            </Button>
            <Button
              disabled={createMutation.isPending || !categoryId.trim() || !nameAr.trim() || !nameEn.trim() || !baseUnitCode.trim()}
              onClick={() => createMutation.mutate()}
            >
              {tCommon("save")}
            </Button>
          </div>
        }
      >
        <div className="space-y-3">
          <Field id="mat-cat" label={t("categoryId")} required>
            <Input id="mat-cat" dir="ltr" value={categoryId} onChange={(e) => setCategoryId(e.target.value)} />
          </Field>
          <Field id="mat-name-en" label={t("nameEn")} required>
            <Input id="mat-name-en" value={nameEn} onChange={(e) => setNameEn(e.target.value)} />
          </Field>
          <Field id="mat-name-ar" label={t("nameAr")} required>
            <Input id="mat-name-ar" value={nameAr} onChange={(e) => setNameAr(e.target.value)} />
          </Field>
          <Field id="mat-unit" label={t("baseUnit")} required>
            <Input id="mat-unit" dir="ltr" value={baseUnitCode} onChange={(e) => setBaseUnitCode(e.target.value)} />
          </Field>
        </div>
      </Drawer>

      <Drawer
        open={Boolean(editTarget)}
        onOpenChange={(open) => !open && setEditTarget(null)}
        title={t("editMaterial")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={() => setEditTarget(null)}>
              {tCommon("cancel")}
            </Button>
            <Button
              disabled={updateMutation.isPending || !editNameAr.trim() || !editNameEn.trim()}
              onClick={() => editTarget && updateMutation.mutate(editTarget)}
            >
              {tCommon("save")}
            </Button>
          </div>
        }
      >
        <div className="space-y-3">
          <Field id="mat-edit-en" label={t("nameEn")} required>
            <Input id="mat-edit-en" value={editNameEn} onChange={(e) => setEditNameEn(e.target.value)} />
          </Field>
          <Field id="mat-edit-ar" label={t("nameAr")} required>
            <Input id="mat-edit-ar" value={editNameAr} onChange={(e) => setEditNameAr(e.target.value)} />
          </Field>
        </div>
      </Drawer>

      <ConfirmDialog
        open={Boolean(aliasTarget)}
        onOpenChange={(open) => !open && setAliasTarget(null)}
        title={t("addAlias")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={aliasMutation.isPending}
        disabled={!aliasText.trim()}
        onConfirm={() => aliasTarget && aliasMutation.mutate(aliasTarget)}
      >
        <Field id="mat-alias" label={t("aliasText")} required>
          <Input id="mat-alias" value={aliasText} onChange={(e) => setAliasText(e.target.value)} />
        </Field>
      </ConfirmDialog>

      <ConfirmDialog
        open={Boolean(mergeTarget)}
        onOpenChange={(open) => !open && setMergeTarget(null)}
        title={t("merge")}
        confirmLabel={t("merge")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={mergeMutation.isPending}
        disabled={!mergeToId || !mergeReason.trim()}
        onConfirm={() => mergeTarget && mergeMutation.mutate(mergeTarget)}
      >
        <div className="space-y-3">
          <Field id="mat-merge-target" label={t("targetMaterial")} required>
            <Select id="mat-merge-target" value={mergeToId} onChange={(e) => setMergeToId(e.target.value)}>
              <option value="">—</option>
              {items.filter((m) => m.id !== mergeTarget?.id).map((m) => (
                <option key={m.id} value={m.id}>{m.code} — {locale === "ar" ? m.nameAr : m.nameEn}</option>
              ))}
            </Select>
          </Field>
          <Field id="mat-merge-reason" label={t("reason")} required>
            <Textarea id="mat-merge-reason" value={mergeReason} onChange={(e) => setMergeReason(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>
    </>
  );
}
