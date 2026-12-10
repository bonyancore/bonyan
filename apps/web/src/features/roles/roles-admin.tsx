"use client";

import { useState, type FormEvent } from "react";
import { Check, Plus, RefreshCw, Shield, Trash2 } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import {
  useCreateRole,
  useDeleteRole,
  usePermissionsCatalogue,
  useRolesList,
} from "./queries";
import type { RolePermissionEntry, RoleSummary } from "./api";
import { RoleEditorDrawer } from "./role-editor-drawer";

function getPermissionCode(entry: RolePermissionEntry): string {
  if (typeof entry === "string") return entry;
  return entry.code ?? entry.permissionCode ?? "";
}

function hasModuleAccess(
  role: RoleSummary,
  moduleName: string,
  modulePermissionCodes: Set<string>,
): boolean {
  const perms = role.permissions ?? [];
  return perms.some((entry) => {
    const code = getPermissionCode(entry);
    if (code === "*") return true;
    if (typeof entry !== "string" && entry.module?.toLowerCase() === moduleName.toLowerCase()) {
      return true;
    }
    if (modulePermissionCodes.has(code)) return true;
    return code.toLowerCase().startsWith(`${moduleName.toLowerCase()}.`);
  });
}

export function RolesAdmin() {
  const t = useTranslations("roles");
  const locale = useLocale();
  const rolesQuery = useRolesList();
  const permissionsQuery = usePermissionsCatalogue();
  const createRole = useCreateRole();
  const deleteRole = useDeleteRole();

  const getRoleDisplayName = (role: RoleSummary) =>
    locale === "ar"
      ? (role.nameAr ?? role.nameEn ?? role.name ?? role.code ?? role.id)
      : (role.nameEn ?? role.nameAr ?? role.name ?? role.code ?? role.id);

  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [showForm, setShowForm] = useState(false);
  const [editingRole, setEditingRole] = useState<RoleSummary | null>(null);

  const handleCreate = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const trimmed = name.trim();
    if (!trimmed) return;
    const slug =
      trimmed
        .toLowerCase()
        .replace(/[^a-z0-9]+/g, "_")
        .replace(/^_|_$/g, "") || `role_${Date.now()}`;
    const code = `custom.${slug}`;
    await createRole.mutateAsync({
      code,
      nameAr: trimmed,
      nameEn: trimmed,
      description: description.trim() || undefined,
    });
    setName("");
    setDescription("");
    setShowForm(false);
  };

  const roles = rolesQuery.data ?? [];
  const catalogue = permissionsQuery.data ?? [];

  const moduleColumns = Array.from(
    catalogue.reduce((map, perm) => {
      const mod = perm.module?.trim() || perm.code?.split(".")[0] || "general";
      if (!map.has(mod)) {
        map.set(mod, new Set<string>());
      }
      if (perm.code) {
        map.get(mod)!.add(perm.code);
      }
      return map;
    }, new Map<string, Set<string>>()),
  ).map(([name, codes]) => ({ name, codes }));

  return (
    <div className="space-y-4">
      <div className="flex items-center justify-end">
        <Button
          type="button"
          size="sm"
          onClick={() => setShowForm((prev) => !prev)}
        >
          <Plus className="me-1.5 h-4 w-4" aria-hidden="true" />
          {t("newRole")}
        </Button>
      </div>

      {showForm ? (
        <Card className="border border-border bg-card p-5">
          <form onSubmit={handleCreate} className="space-y-3">
            <div>
              <label
                htmlFor="role-name"
                className="mb-1 block text-caption font-medium text-foreground"
              >
                {t("nameLabel")}
              </label>
              <input
                id="role-name"
                type="text"
                required
                value={name}
                onChange={(e) => setName(e.target.value)}
                placeholder={t("namePlaceholder")}
                className="w-full rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground focus:border-primary focus:outline-none"
              />
            </div>

            <div>
              <label
                htmlFor="role-description"
                className="mb-1 block text-caption font-medium text-foreground"
              >
                {t("descriptionLabel")}
              </label>
              <input
                id="role-description"
                type="text"
                value={description}
                onChange={(e) => setDescription(e.target.value)}
                placeholder={t("descriptionPlaceholder")}
                className="w-full rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground focus:border-primary focus:outline-none"
              />
            </div>

            <div className="flex items-center justify-end gap-2">
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => setShowForm(false)}
              >
                {t("cancel")}
              </Button>
              <Button
                type="submit"
                size="sm"
                disabled={createRole.isPending || !name.trim()}
              >
                {createRole.isPending ? t("creating") : t("create")}
              </Button>
            </div>
          </form>
        </Card>
      ) : null}

      {rolesQuery.isLoading ? (
        <Card className="border border-border bg-card p-6">
          <div className="mb-4 h-6 w-44 animate-pulse rounded bg-sand-200" />
          <div className="space-y-3">
            {[1, 2, 3, 4].map((row) => (
              <div key={row} className="h-10 w-full animate-pulse rounded bg-sand-200" />
            ))}
          </div>
        </Card>
      ) : rolesQuery.isError ? (
        <Card className="border border-danger-700/30 bg-danger-100 p-6 text-center">
          <p className="text-caption text-danger-900">{t("loadError")}</p>
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="mt-3"
            onClick={() => void rolesQuery.refetch()}
          >
            <RefreshCw className="me-1.5 h-4 w-4" aria-hidden="true" />
            {t("retry")}
          </Button>
        </Card>
      ) : roles.length === 0 ? (
        <Card className="border border-border bg-card p-8 text-center">
          <Shield className="mx-auto mb-2 h-8 w-8 text-muted-foreground" aria-hidden="true" />
          <p className="text-ui font-medium text-foreground">{t("emptyTitle")}</p>
          <p className="mt-1 text-caption text-muted-foreground">{t("emptyDescription")}</p>
        </Card>
      ) : (
        <Card className="overflow-hidden border border-border bg-card p-6">
          <h2 className="mb-4 text-h2 text-foreground">{t("matrixTitle")}</h2>

          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-start">
              <thead>
                <tr className="border-b border-border text-caption font-medium text-muted-foreground">
                  <th className="py-3 pe-4 text-start font-medium" />
                  {moduleColumns.map((col) => (
                    <th key={col.name} className="px-4 py-3 text-center font-medium capitalize">
                      {col.name}
                    </th>
                  ))}
                  <th className="w-10 py-3 ps-2" />
                </tr>
              </thead>
              <tbody className="divide-y divide-border">
                {roles.map((role) => (
                  <tr
                    key={role.id}
                    onClick={() => setEditingRole(role)}
                    className="cursor-pointer transition-colors hover:bg-hover/40"
                  >
                    <td className="py-4 pe-4 text-ui font-semibold text-foreground">
                      <div className="flex items-center gap-2">
                        <span>{getRoleDisplayName(role)}</span>
                        {role.isSystem ? (
                          <span className="rounded bg-sand-200 px-1.5 py-0.5 text-micro font-normal text-ink-700">
                            {t("systemBadge")}
                          </span>
                        ) : null}
                      </div>
                    </td>
                    {moduleColumns.map((col) => {
                      const allowed = hasModuleAccess(role, col.name, col.codes);
                      return (
                        <td key={col.name} className="px-4 py-4 text-center">
                          {allowed ? (
                            <span className="inline-flex items-center gap-1 rounded-md bg-ok-100 px-2.5 py-0.5 text-caption font-medium text-ok-800">
                              <Check className="h-3.5 w-3.5" aria-hidden="true" />
                              {t("yes")}
                            </span>
                          ) : (
                            <span className="text-caption text-muted-foreground">–</span>
                          )}
                        </td>
                      );
                    })}
                    <td className="py-4 ps-2 text-end">
                      {!role.isSystem ? (
                        <Button
                          type="button"
                          variant="ghost"
                          size="sm"
                          aria-label={t("deleteRole")}
                          disabled={deleteRole.isPending}
                          onClick={() => deleteRole.mutate(role.id)}
                        >
                          <Trash2 className="h-4 w-4 text-danger-700" aria-hidden="true" />
                        </Button>
                      ) : null}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      )}

      {editingRole ? (
        <RoleEditorDrawer
          key={editingRole.id}
          role={editingRole}
          roleDisplayName={getRoleDisplayName(editingRole)}
          catalogue={catalogue}
          onClose={() => setEditingRole(null)}
        />
      ) : null}

      <div className="rounded-lg border border-warn-700/20 bg-warn-100 px-4 py-3 text-caption text-warn-900">
        {t("securityNote")}
      </div>
    </div>
  );
}
