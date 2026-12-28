"use client";

import { useMemo, useState, type FormEvent } from "react";
import { useSearchParams } from "next/navigation";
import * as Dialog from "@radix-ui/react-dialog";
import { Check, X } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { MatrixTable, type MatrixColumn, type MatrixRow } from "@/components/ui/matrix-table";
import { StatusChip } from "@/components/ui/status-chip";
import { useActiveProject } from "@/features/projects/active-project";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useModuleReadOnly } from "@/features/entitlements";
import { resolveErrorKey } from "@/lib/api/errors";
import type { RoleSummary } from "./api";
import { computeRoleCapabilities, type CapabilityGroupKey } from "./capability-groups";
import { useCreateRole, usePermissionsCatalogue, useRoleDetailsMap, useRoles } from "./queries";
import { RoleEditorDrawer } from "./role-editor-drawer";

export function RolesAdmin() {
  const t = useTranslations("roles");
  const tNav = useTranslations("nav");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { activeProject } = useActiveProject();
  const canManage = useCan(PERMISSIONS.ROLE_MANAGE);
  const isReadOnly = useModuleReadOnly();

  const { data: roles = [], isLoading, isError, error, refetch } = useRoles();
  const { data: catalogue = [] } = usePermissionsCatalogue();

  const internalRoles = useMemo(
    () => roles.filter((r) => r.audience?.toLowerCase() !== "external"),
    [roles],
  );
  const roleDetailsMap = useRoleDetailsMap(internalRoles.map((r) => r.id));

  const searchParams = useSearchParams();
  const roleIdParam = searchParams?.get("roleId")?.trim() ?? "";
  const [selectedRole, setSelectedRole] = useState<RoleSummary | null>(null);
  const [dismissedRoleParam, setDismissedRoleParam] = useState<string | null>(null);
  const [createOpen, setCreateOpen] = useState(false);
  const [code, setCode] = useState("");
  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [description, setDescription] = useState("");
  const [cloneFrom, setCloneFrom] = useState("");
  const [createError, setCreateError] = useState<string | null>(null);

  // Derive deep-linked role directly instead of syncing inside an Effect.
  const activeSelectedRole = useMemo(() => {
    if (selectedRole) return selectedRole;
    if (!roleIdParam || dismissedRoleParam === roleIdParam || isLoading) return null;
    return internalRoles.find((role) => role.id === roleIdParam) ?? null;
  }, [selectedRole, roleIdParam, dismissedRoleParam, isLoading, internalRoles]);

  const createRole = useCreateRole();

  const openCreateDialog = (prefillCloneCode = "") => {
    setCode("");
    setNameAr("");
    setNameEn("");
    setDescription("");
    setCloneFrom(prefillCloneCode);
    setCreateError(null);
    setCreateOpen(true);
  };

  const handleCreate = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setCreateError(null);
    try {
      const created = await createRole.mutateAsync({
        code: code.trim(),
        nameAr: nameAr.trim(),
        nameEn: nameEn.trim() || nameAr.trim(),
        description: description.trim() || null,
        cloneFrom: cloneFrom || null,
      });
      setCreateOpen(false);
      setSelectedRole(created);
    } catch (err) {
      setCreateError(tErrors(resolveErrorKey(err)));
    }
  };

  const columns: MatrixColumn<CapabilityGroupKey>[] = [
    { key: "approvals", label: t("colApprovals") },
    { key: "costs", label: t("colCosts") },
    { key: "procurement", label: t("colProcurement") },
    { key: "site", label: t("colSite") },
  ];

  const rows: MatrixRow<RoleSummary, CapabilityGroupKey>[] = internalRoles.map((role) => {
    const detail = roleDetailsMap.get(role.id);
    const grantedCodes = (detail?.permissions ?? role.permissions ?? []).map(
      (p) => p.permissionCode,
    );
    const caps = computeRoleCapabilities(grantedCodes, catalogue);
    const displayName =
      locale === "ar"
        ? role.nameAr || role.nameEn || role.code
        : role.nameEn || role.nameAr || role.code;
    const isSystem = role.kind?.toLowerCase() === "system";

    const renderCell = (groupKey: CapabilityGroupKey) => {
      const cap = caps[groupKey];
      if (!cap.granted) {
        return <span className="text-muted-foreground">—</span>;
      }
      return (
        <span
          title={t("permissionCountTooltip", { count: cap.count })}
          className="inline-flex justify-center"
        >
          <StatusChip tone="ok">
            <Check className="size-3.5" aria-hidden />
            {t("yes")}
          </StatusChip>
        </span>
      );
    };

    return {
      id: role.id,
      data: role,
      onClick: (r) => setSelectedRole(r),
      label: (
        <div className="flex flex-wrap items-center gap-2">
          <span>{displayName}</span>
          <StatusChip tone={isSystem ? "neutral" : "primary"}>
            {isSystem ? t("systemBadge") : t("customBadge")}
          </StatusChip>
        </div>
      ),
      cells: {
        approvals: renderCell("approvals"),
        costs: renderCell("costs"),
        procurement: renderCell("procurement"),
        site: renderCell("site"),
      },
    };
  });

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="flex items-center gap-1.5 text-caption text-muted-foreground">
          <span>{tNav("system")}</span>
          {activeProject?.code ? (
            <>
              <span>/</span>
              <span className="num font-mono">{activeProject.code}</span>
            </>
          ) : null}
        </div>
        <PageHeader
          title={t("title")}
          subtitle={t("subtitle")}
          action={
            canManage && !isReadOnly ? (
              <Button onClick={() => openCreateDialog("")}>{t("newRole")}</Button>
            ) : null
          }
        />
      </div>

      {isLoading ? (
        <Card className="h-64 animate-pulse p-6" />
      ) : isError ? (
        <InfoBanner
          tone="danger"
          action={
            <Button size="sm" variant="outline" onClick={() => refetch()}>
              {t("retry")}
            </Button>
          }
        >
          {tErrors(resolveErrorKey(error))}
        </InfoBanner>
      ) : internalRoles.length === 0 ? (
        <EmptyState
          title={t("emptyTitle")}
          description={t("emptyDescription")}
          action={
            canManage && !isReadOnly ? (
              <Button onClick={() => openCreateDialog("")}>{t("newRole")}</Button>
            ) : null
          }
        />
      ) : (
        <MatrixTable
          title={t("matrixTitle")}
          rowHeaderLabel={t("colRole")}
          columns={columns}
          rows={rows}
          caption={t("matrixTitle")}
        />
      )}

      <InfoBanner tone="warn">{t("securityNote")}</InfoBanner>

      <RoleEditorDrawer
        role={activeSelectedRole}
        open={Boolean(activeSelectedRole)}
        onOpenChange={(open) => {
          if (!open) {
            setSelectedRole(null);
            if (roleIdParam) setDismissedRoleParam(roleIdParam);
          }
        }}
        onCloneRole={(sourceCode) => openCreateDialog(sourceCode)}
      />

      <Dialog.Root open={createOpen} onOpenChange={setCreateOpen}>
        <Dialog.Portal>
          <Dialog.Overlay className="fixed inset-0 z-50 bg-ink-950/40" />
          <Dialog.Content className="fixed start-1/2 top-1/2 z-50 w-[calc(100%-2rem)] max-w-md -translate-x-1/2 -translate-y-1/2 rounded-lg bg-card p-6 text-card-foreground shadow-lg outline-none rtl:translate-x-1/2">
            <div className="flex items-start justify-between gap-4">
              <Dialog.Title className="text-h2 text-foreground">
                {t("newRole")}
              </Dialog.Title>
              <Dialog.Close
                aria-label={tCommon("cancel")}
                className="rounded-md p-1.5 text-muted-foreground hover:bg-hover hover:text-foreground"
              >
                <X className="size-4" aria-hidden />
              </Dialog.Close>
            </div>

            <form onSubmit={handleCreate} className="mt-4 space-y-4">
              {createError ? <InfoBanner tone="danger">{createError}</InfoBanner> : null}

              <Field id="role-code" label={t("codeLabel")} required>
                <Input
                  id="role-code"
                  value={code}
                  onChange={(e) => setCode(e.target.value)}
                  placeholder="site_accountant"
                  required
                />
              </Field>
              <Field id="role-name-ar" label={t("nameArLabel")} required>
                <Input
                  id="role-name-ar"
                  value={nameAr}
                  onChange={(e) => setNameAr(e.target.value)}
                  placeholder={t("namePlaceholder")}
                  required
                />
              </Field>
              <Field id="role-name-en" label={t("nameEnLabel")}>
                <Input
                  id="role-name-en"
                  value={nameEn}
                  onChange={(e) => setNameEn(e.target.value)}
                />
              </Field>
              <Field id="role-desc" label={t("descriptionLabel")}>
                <Textarea
                  id="role-desc"
                  value={description}
                  onChange={(e) => setDescription(e.target.value)}
                  placeholder={t("descriptionPlaceholder")}
                />
              </Field>
              <Field id="role-clone" label={t("cloneFromLabel")}>
                <Select
                  id="role-clone"
                  value={cloneFrom}
                  onChange={(e) => setCloneFrom(e.target.value)}
                >
                  <option value="">{t("noClone")}</option>
                  {internalRoles.map((r) => (
                    <option key={r.id} value={r.code}>
                      {locale === "ar" ? r.nameAr || r.code : r.nameEn || r.code}
                    </option>
                  ))}
                </Select>
              </Field>

              <div className="flex items-center justify-end gap-2 pt-2">
                <Button variant="outline" onClick={() => setCreateOpen(false)}>
                  {t("cancel")}
                </Button>
                <Button type="submit" disabled={createRole.isPending}>
                  {createRole.isPending ? t("creating") : t("create")}
                </Button>
              </div>
            </form>
          </Dialog.Content>
        </Dialog.Portal>
      </Dialog.Root>
    </div>
  );
}
