"use client";

import { useMemo, useState } from "react";
import { Lock, Plus, Trash2 } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Drawer } from "@/components/ui/drawer";
import { Field, Input, Select, Switch, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useEntitlements, useModuleReadOnly } from "@/features/entitlements";
import { resolveErrorKey } from "@/lib/api/errors";
import type {
  PermissionItem,
  RoleDetail,
  RoleLimitInput,
  RolePermissionGrantInput,
  RoleSummary,
} from "./api";
import {
  useDeleteRole,
  usePermissionsCatalogue,
  useRoleDetail,
  useSetRoleLimits,
  useSetRolePermissions,
  useUpdateRole,
} from "./queries";

const PLAN_RANK: Record<string, number> = {
  starter: 1,
  growth: 2,
  enterprise: 3,
};

export function RoleEditorDrawer({
  role,
  open,
  onOpenChange,
  onCloneRole,
}: {
  role: RoleSummary | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onCloneRole?: (sourceRoleCode: string) => void;
}) {
  const t = useTranslations("roles");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { data: detail } = useRoleDetail(open && role ? role.id : null);
  const { data: catalogue = [] } = usePermissionsCatalogue();
  const [dirty, setDirty] = useState(false);
  const [confirmDiscardOpen, setConfirmDiscardOpen] = useState(false);

  const resolvedRole = detail ?? role;
  const title = resolvedRole
    ? locale === "ar"
      ? resolvedRole.nameAr || resolvedRole.nameEn || resolvedRole.code
      : resolvedRole.nameEn || resolvedRole.nameAr || resolvedRole.code
    : "";

  const handleOpenChange = (nextOpen: boolean) => {
    if (!nextOpen && dirty) {
      setConfirmDiscardOpen(true);
      return;
    }
    setDirty(false);
    onOpenChange(nextOpen);
  };

  return (
    <>
      <Drawer
        open={open && Boolean(role)}
        onOpenChange={handleOpenChange}
        title={title}
        description={resolvedRole?.description ?? undefined}
        closeLabel={tCommon("cancel")}
        size="lg"
      >
        {resolvedRole ? (
          <RoleEditorContent
            key={`${resolvedRole.id}-${detail ? "loaded" : "summary"}`}
            role={resolvedRole}
            detail={detail}
            catalogue={catalogue}
            onDirtyChange={setDirty}
            onClose={() => {
              setDirty(false);
              onOpenChange(false);
            }}
            onCloneRole={onCloneRole}
          />
        ) : null}
      </Drawer>

      <ConfirmDialog
        open={confirmDiscardOpen}
        onOpenChange={setConfirmDiscardOpen}
        title={t("unsavedTitle")}
        description={t("unsavedBody")}
        confirmLabel={t("discardChanges")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        onConfirm={() => {
          setConfirmDiscardOpen(false);
          setDirty(false);
          onOpenChange(false);
        }}
      />
    </>
  );
}

function RoleEditorContent({
  role,
  detail,
  catalogue,
  onDirtyChange,
  onClose,
  onCloneRole,
}: {
  role: RoleSummary;
  detail: RoleDetail | undefined;
  catalogue: PermissionItem[];
  onDirtyChange: (dirty: boolean) => void;
  onClose: () => void;
  onCloneRole?: (sourceRoleCode: string) => void;
}) {
  const t = useTranslations("roles");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const tErrors = useTranslations("errors");
  const { push } = useToast();
  const canManage = useCan(PERMISSIONS.ROLE_MANAGE);
  const isReadOnlyModule = useModuleReadOnly();
  const { data: entitlements } = useEntitlements();

  const isSystem = role.kind?.toLowerCase() === "system";
  const editable = canManage && !isReadOnlyModule && !isSystem;

  const setPermissions = useSetRolePermissions(role.id);
  const setLimits = useSetRoleLimits(role.id);
  const updateRoleMutation = useUpdateRole(role.id);
  const removeRole = useDeleteRole();

  const [tab, setTab] = useState<"permissions" | "limits" | "users">("permissions");
  const [editMetaOpen, setEditMetaOpen] = useState(false);
  const [editNameAr, setEditNameAr] = useState(role.nameAr);
  const [editNameEn, setEditNameEn] = useState(role.nameEn);
  const [editDesc, setEditDesc] = useState(role.description ?? "");
  const [search, setSearch] = useState("");
  const [reason, setReason] = useState("");
  const [confirmDeleteOpen, setConfirmDeleteOpen] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const initialGrants = useMemo(() => {
    const map = new Map<string, string>();
    for (const p of detail?.permissions ?? role.permissions ?? []) {
      map.set(p.permissionCode, p.fieldScope || "all");
    }
    return map;
  }, [detail, role.permissions]);

  const [grants, setGrants] = useState<Map<string, string>>(() => new Map(initialGrants));
  const [limits, setLimitsState] = useState<RoleLimitInput[]>(() =>
    (detail?.limits ?? role.limits ?? []).map((l) => ({
      recordType: l.recordType,
      maxAmount: l.maxAmount,
      currency: l.currency,
      IsUnlimited: l.isUnlimited,
    })) as unknown as RoleLimitInput[],
  );

  const tenantPlanRank = PLAN_RANK[(entitlements?.planCode ?? "enterprise").toLowerCase()] ?? 3;

  const groupedCatalogue = useMemo(() => {
    const q = search.trim().toLowerCase();
    const groups = new Map<string, PermissionItem[]>();
    for (const item of catalogue) {
      if (
        q &&
        !item.code.toLowerCase().includes(q) &&
        !item.nameAr.toLowerCase().includes(q) &&
        !item.nameEn.toLowerCase().includes(q)
      ) {
        continue;
      }
      const mod = item.module || "platform";
      const list = groups.get(mod) ?? [];
      list.push(item);
      groups.set(mod, list);
    }
    return [...groups.entries()];
  }, [catalogue, search]);

  const hasSensitiveSelected = useMemo(() => {
    for (const code of grants.keys()) {
      const meta = catalogue.find((c) => c.code === code);
      if (meta?.isSensitive) {
        return true;
      }
    }
    return false;
  }, [grants, catalogue]);

  const togglePermission = (code: string) => {
    onDirtyChange(true);
    setGrants((prev) => {
      const next = new Map(prev);
      if (next.has(code)) {
        next.delete(code);
      } else {
        next.set(code, "all");
      }
      return next;
    });
  };

  const handleSavePermissions = async () => {
    setErrorMsg(null);
    if (hasSensitiveSelected && !reason.trim()) {
      setErrorMsg(t("reasonRequired"));
      return;
    }
    const payload: RolePermissionGrantInput[] = [...grants.entries()].map(
      ([permissionCode, fieldScope]) => ({
        permissionCode,
        fieldScope,
      }),
    );
    try {
      await setPermissions.mutateAsync({
        permissions: payload,
        reason: reason.trim() || null,
      });
      onDirtyChange(false);
      push(t("savedSuccess"), "ok");
    } catch (err) {
      setErrorMsg(tErrors(resolveErrorKey(err)));
    }
  };

  const handleSaveLimits = async () => {
    setErrorMsg(null);
    try {
      await setLimits.mutateAsync({ limits });
      onDirtyChange(false);
      push(t("savedSuccess"), "ok");
    } catch (err) {
      setErrorMsg(tErrors(resolveErrorKey(err)));
    }
  };

  const handleDelete = async () => {
    setErrorMsg(null);
    try {
      await removeRole.mutateAsync(role.id);
      setConfirmDeleteOpen(false);
      onClose();
    } catch (err) {
      setConfirmDeleteOpen(false);
      setErrorMsg(tErrors(resolveErrorKey(err)));
    }
  };

  return (
    <div className="space-y-5">
      {isSystem ? (
        <InfoBanner
          tone="info"
          action={
            canManage && !isReadOnlyModule && onCloneRole ? (
              <Button
                size="sm"
                variant="outline"
                onClick={() => {
                  onClose();
                  onCloneRole(role.code);
                }}
              >
                {t("cloneAsCustom")}
              </Button>
            ) : null
          }
        >
          <span className="inline-flex items-center gap-1.5">
            <Lock className="size-3.5" aria-hidden />
            {t("systemReadOnlyNote")}
          </span>
        </InfoBanner>
      ) : null}

      {errorMsg ? <InfoBanner tone="danger">{errorMsg}</InfoBanner> : null}

      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border pb-3">
        <div className="flex items-center gap-2">
          <Button
            size="sm"
            variant={tab === "permissions" ? "primary" : "ghost"}
            onClick={() => setTab("permissions")}
          >
            {t("permissionsTab")}
          </Button>
          <Button
            size="sm"
            variant={tab === "limits" ? "primary" : "ghost"}
            onClick={() => setTab("limits")}
          >
            {t("limitsTab")}
          </Button>
          <Button
            size="sm"
            variant={tab === "users" ? "primary" : "ghost"}
            onClick={() => setTab("users")}
          >
            {t("usersTab")}
          </Button>
        </div>
        {editable ? (
          <div className="flex items-center gap-2">
            <Button
              size="sm"
              variant="outline"
              onClick={() => {
                setEditNameAr(role.nameAr);
                setEditNameEn(role.nameEn);
                setEditDesc(role.description ?? "");
                setEditMetaOpen(true);
              }}
            >
              {t("editDetails")}
            </Button>
            <Button
              size="sm"
              variant="danger"
              onClick={() => setConfirmDeleteOpen(true)}
            >
              <Trash2 className="size-3.5" aria-hidden />
              {t("deleteRole")}
            </Button>
          </div>
        ) : null}
      </div>

      <ConfirmDialog
        open={editMetaOpen}
        onOpenChange={setEditMetaOpen}
        title={t("editDetailsTitle")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={updateRoleMutation.isPending}
        disabled={!editNameAr.trim()}
        onConfirm={async () => {
          setErrorMsg(null);
          try {
            await updateRoleMutation.mutateAsync({
              nameAr: editNameAr.trim(),
              nameEn: editNameEn.trim() || editNameAr.trim(),
              description: editDesc.trim() || null,
            });
            setEditMetaOpen(false);
          } catch (err) {
            setErrorMsg(tErrors(resolveErrorKey(err)));
          }
        }}
      >
        <div className="space-y-3">
          <Field id="role-edit-name-ar" label={t("nameArLabel")} required>
            <Input
              id="role-edit-name-ar"
              value={editNameAr}
              onChange={(e) => setEditNameAr(e.target.value)}
            />
          </Field>
          <Field id="role-edit-name-en" label={t("nameEnLabel")}>
            <Input
              id="role-edit-name-en"
              dir="ltr"
              value={editNameEn}
              onChange={(e) => setEditNameEn(e.target.value)}
            />
          </Field>
          <Field id="role-edit-desc" label={t("descriptionLabel")}>
            <Textarea
              id="role-edit-desc"
              value={editDesc}
              onChange={(e) => setEditDesc(e.target.value)}
            />
          </Field>
        </div>
      </ConfirmDialog>

      {tab === "permissions" ? (
        <div className="space-y-4">
          <Input
            placeholder={t("searchPermissions")}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />

          <div className="max-h-96 space-y-4 overflow-y-auto pe-1">
            {groupedCatalogue.map(([moduleCode, items]) => (
              <div key={moduleCode} className="space-y-2">
                <div className="text-overline font-semibold text-ink-600 uppercase">
                  {moduleCode}
                </div>
                <div className="divide-y divide-border rounded-md border border-border">
                  {items.map((perm) => {
                    const checked = grants.has(perm.code);
                    const requiredRank = PLAN_RANK[perm.minPlan?.toLowerCase() ?? "starter"] ?? 1;
                    const planBlocked = requiredRank > tenantPlanRank;
                    const permName = locale === "ar" ? perm.nameAr : perm.nameEn;

                    return (
                      <div
                        key={perm.code}
                        className="flex flex-wrap items-center justify-between gap-3 px-3 py-2.5"
                      >
                        <label className="flex min-w-0 flex-1 cursor-pointer items-start gap-2.5">
                          <input
                            type="checkbox"
                            checked={checked}
                            disabled={!editable || planBlocked}
                            onChange={() => togglePermission(perm.code)}
                            className="mt-1 size-4 accent-primary"
                          />
                          <div className="min-w-0">
                            <div className="flex flex-wrap items-center gap-1.5 font-medium text-foreground">
                              <span>{permName}</span>
                              {perm.isSensitive ? (
                                <StatusChip tone="warn">{t("sensitiveBadge")}</StatusChip>
                              ) : null}
                              {planBlocked ? (
                                <StatusChip tone="neutral">
                                  {t("planBlockedBadge", { plan: perm.minPlan })}
                                </StatusChip>
                              ) : null}
                            </div>
                            <div className="text-caption text-muted-foreground">
                              {perm.code}
                            </div>
                          </div>
                        </label>

                        {checked && perm.isSensitive && editable ? (
                          <Select
                            aria-label={t("fieldScopeLabel")}
                            value={grants.get(perm.code) ?? "all"}
                            onChange={(e) =>
                              setGrants((prev) => {
                                const next = new Map(prev);
                                next.set(perm.code, e.target.value);
                                return next;
                              })
                            }
                            className="h-8 w-36 text-caption"
                          >
                            <option value="all">all</option>
                            <option value="no_costs">no_costs</option>
                          </Select>
                        ) : null}
                      </div>
                    );
                  })}
                </div>
              </div>
            ))}
          </div>

          {editable ? (
            <div className="space-y-3 border-t border-border pt-4">
              {hasSensitiveSelected ? (
                <Field id="role-reason" label={t("reasonLabel")} required>
                  <Textarea
                    id="role-reason"
                    value={reason}
                    onChange={(e) => setReason(e.target.value)}
                  />
                </Field>
              ) : null}
              <Button
                onClick={handleSavePermissions}
                disabled={setPermissions.isPending}
              >
                {setPermissions.isPending ? t("saving") : t("save")}
              </Button>
            </div>
          ) : null}
        </div>
      ) : tab === "limits" ? (
        <div className="space-y-4">
          {limits.length === 0 ? (
            <p className="text-caption text-muted-foreground">{t("noLimits")}</p>
          ) : (
            <div className="space-y-3">
              {limits.map((lim, idx) => (
                <div
                  key={idx}
                  className="grid grid-cols-1 gap-2 rounded-md border border-border p-3 sm:grid-cols-4"
                >
                  <Input
                    value={lim.recordType}
                    disabled={!editable}
                    onChange={(e) =>
                      setLimitsState((prev) =>
                        prev.map((item, i) =>
                          i === idx ? { ...item, recordType: e.target.value } : item,
                        ),
                      )
                    }
                    placeholder="purchase_order"
                  />
                  <Input
                    type="number"
                    className="num"
                    value={String(lim.maxAmount ?? 0)}
                    disabled={!editable || Boolean(lim.isUnlimited)}
                    onChange={(e) =>
                      setLimitsState((prev) =>
                        prev.map((item, i) =>
                          i === idx
                            ? { ...item, maxAmount: Number(e.target.value) || 0 }
                            : item,
                        ),
                      )
                    }
                  />
                  <Input
                    value={lim.currency}
                    disabled={!editable}
                    onChange={(e) =>
                      setLimitsState((prev) =>
                        prev.map((item, i) =>
                          i === idx ? { ...item, currency: e.target.value } : item,
                        ),
                      )
                    }
                  />
                  <div className="flex items-center justify-between gap-2">
                    <span className="text-caption">{t("unlimited")}</span>
                    <Switch
                      checked={Boolean(lim.isUnlimited)}
                      disabled={!editable}
                      label={t("unlimited")}
                      onCheckedChange={(checked) =>
                        setLimitsState((prev) =>
                          prev.map((item, i) =>
                            i === idx ? { ...item, isUnlimited: checked } : item,
                          ),
                        )
                      }
                    />
                  </div>
                </div>
              ))}
            </div>
          )}

          {editable ? (
            <div className="flex items-center gap-2">
              <Button
                variant="outline"
                size="sm"
                onClick={() =>
                  setLimitsState((prev) => [
                    ...prev,
                    {
                      recordType: "purchase_order",
                      maxAmount: 100000,
                      currency: "SAR",
                      isUnlimited: false,
                    },
                  ])
                }
              >
                <Plus className="size-4" aria-hidden />
                {t("addLimit")}
              </Button>
              <Button onClick={handleSaveLimits} disabled={setLimits.isPending}>
                {setLimits.isPending ? t("saving") : t("save")}
              </Button>
            </div>
          ) : null}
        </div>
      ) : (
        <p className="text-caption text-muted-foreground">{t("usersListUnavailable")}</p>
      )}

      <ConfirmDialog
        open={confirmDeleteOpen}
        onOpenChange={setConfirmDeleteOpen}
        title={t("deleteConfirmTitle")}
        description={t("deleteConfirmBody")}
        confirmLabel={t("deleteRole")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={removeRole.isPending}
        onConfirm={handleDelete}
      />
    </div>
  );
}
