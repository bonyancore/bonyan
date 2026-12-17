"use client";

import { useState, type FormEvent } from "react";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { useAuthStore } from "@/features/auth/store";
import { fetchMyPermissions } from "@/features/auth/api";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useModuleReadOnly } from "@/features/entitlements";
import {
  addProjectMember,
  listProjectMembers,
  removeProjectMember,
  updateProjectMember,
  type ProjectMemberItem,
} from "@/features/project-members/api";
import { buildUpdateProjectMemberPayload } from "@/features/project-members/patch-member";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { useUserDirectory } from "@/features/users/use-user-directory";
import { resolveErrorKey } from "@/lib/api/errors";
import { useAssignUserRoles, useRoles, useUserRoles } from "./queries";

export function UserRolesAdmin() {
  const t = useTranslations("roles");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { push } = useToast();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProject, activeProjectId } = useActiveProject();
  const { users, resolveUserName } = useUserDirectory();
  const qc = useQueryClient();

  const canManageUsers = useCan(PERMISSIONS.USER_MANAGE);
  const canManageMembers = useCan(PERMISSIONS.PROJECT_MEMBER_MANAGE);
  const isReadOnly = useModuleReadOnly();

  const { data: roles = [] } = useRoles();
  const [selectedUserId, setSelectedUserId] = useState("");
  const [manualUserId, setManualUserId] = useState("");
  const targetUserId = (selectedUserId || manualUserId).trim() || null;

  const { data: userRoles = [] } = useUserRoles(targetUserId);
  const assignRoles = useAssignUserRoles(targetUserId ?? "");

  const [selectedRoleCodes, setSelectedRoleCodes] = useState<string[]>([]);
  const [validFrom, setValidFrom] = useState("");
  const [validTo, setValidTo] = useState("");
  const [roleError, setRoleError] = useState<string | null>(null);

  const { data: membersRaw } = useQuery({
    queryKey: tenantQueryKey(tenantId, "project-members", activeProjectId ?? "none"),
    queryFn: ({ signal }) => listProjectMembers(activeProjectId!, signal),
    enabled: Boolean(tenantId) && Boolean(activeProjectId),
  });

  const members: ProjectMemberItem[] = (() => {
    const raw = membersRaw?.data as unknown as
      | ProjectMemberItem[]
      | { items?: ProjectMemberItem[] }
      | undefined;
    return Array.isArray(raw) ? raw : Array.isArray(raw?.items) ? raw.items : [];
  })();

  const addMember = useMutation({
    mutationFn: (input: { userId: string; roleCodes: string[]; canSeeCosts: boolean | null }) =>
      addProjectMember(activeProjectId!, {
        userId: input.userId,
        roleCodes: input.roleCodes,
        canSeeCosts: input.canSeeCosts,
      }),
    onSuccess: (_data, variables) => {
      void qc.invalidateQueries({
        queryKey: tenantQueryKey(tenantId, "project-members", activeProjectId ?? "none"),
      });
      const currentUserId = useAuthStore.getState().user?.id ?? null;
      if (variables.userId === currentUserId && activeProjectId) {
        fetchMyPermissions(activeProjectId)
          .then((perms) => useAuthStore.getState().setProjectPermissions(perms))
          .catch(() => undefined);
      }
    },
  });

  const patchMember = useMutation({
    mutationFn: (input: { userId: string; endedOn?: string | null; canSeeCosts?: boolean | null }) =>
      updateProjectMember(
        activeProjectId!,
        input.userId,
        buildUpdateProjectMemberPayload({
          endedOn: input.endedOn,
          canSeeCosts: input.canSeeCosts,
        }),
      ),
    onSuccess: (_data, variables) => {
      void qc.invalidateQueries({
        queryKey: tenantQueryKey(tenantId, "project-members", activeProjectId ?? "none"),
      });
      const currentUserId = useAuthStore.getState().user?.id ?? null;
      if (variables.userId === currentUserId && activeProjectId) {
        fetchMyPermissions(activeProjectId)
          .then((perms) => useAuthStore.getState().setProjectPermissions(perms))
          .catch(() => undefined);
      }
    },
  });

  const deleteMember = useMutation({
    mutationFn: (userId: string) => removeProjectMember(activeProjectId!, userId),
    onSuccess: (_data, userId) => {
      void qc.invalidateQueries({
        queryKey: tenantQueryKey(tenantId, "project-members", activeProjectId ?? "none"),
      });
      const currentUserId = useAuthStore.getState().user?.id ?? null;
      if (userId === currentUserId && activeProjectId) {
        fetchMyPermissions(activeProjectId)
          .then((perms) => useAuthStore.getState().setProjectPermissions(perms))
          .catch(() => undefined);
      }
    },
  });

  const [newMemberUserId, setNewMemberUserId] = useState("");
  const [newMemberRoles, setNewMemberRoles] = useState("site_engineer");
  const [newMemberCosts, setNewMemberCosts] = useState<"inherit" | "yes" | "no">("inherit");
  const [memberError, setMemberError] = useState<string | null>(null);

  const handleAssignRoles = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (!targetUserId) return;
    setRoleError(null);
    try {
      await assignRoles.mutateAsync({
        roles: selectedRoleCodes.map((roleCode) => ({
          roleCode,
          validFrom: validFrom || null,
          validTo: validTo || null,
        })),
      });
      push(t("savedSuccess"), "ok");
    } catch (err) {
      setRoleError(tErrors(resolveErrorKey(err)));
    }
  };

  const handleAddMember = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (!activeProjectId || !newMemberUserId.trim()) return;
    setMemberError(null);
    try {
      await addMember.mutateAsync({
        userId: newMemberUserId.trim(),
        roleCodes: newMemberRoles
          .split(",")
          .map((s) => s.trim())
          .filter(Boolean),
        canSeeCosts:
          newMemberCosts === "inherit" ? null : newMemberCosts === "yes",
      });
      setNewMemberUserId("");
      push(t("savedSuccess"), "ok");
    } catch (err) {
      setMemberError(tErrors(resolveErrorKey(err)));
    }
  };

  return (
    <div className="space-y-6">
      <Card className="space-y-4 p-5">
        <h2 className="text-h2 text-foreground">{t("userRolesTitle")}</h2>
        {roleError ? <InfoBanner tone="danger">{roleError}</InfoBanner> : null}

        <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
          <Field id="user-select" label={t("userIdLabel")}>
            <Select
              id="user-select"
              value={selectedUserId}
              onChange={(e) => setSelectedUserId(e.target.value)}
            >
              <option value="">—</option>
              {users.map((u) => (
                <option key={u.id} value={u.id}>
                  {u.displayName ?? u.email ?? u.id}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="user-manual-id" label="UUID">
            <Input
              id="user-manual-id"
              value={manualUserId}
              onChange={(e) => setManualUserId(e.target.value)}
              placeholder="00000000-0000-0000-0000-000000000000"
            />
          </Field>
        </div>

        {targetUserId ? (
          <form onSubmit={handleAssignRoles} className="space-y-4 border-t border-border pt-4">
            <div className="flex flex-wrap gap-2">
              {userRoles.map((ur) => (
                <StatusChip key={ur.roleId} tone="primary">
                  {locale === "ar" ? ur.roleNameAr : ur.roleNameEn}
                </StatusChip>
              ))}
            </div>

            <div className="grid grid-cols-1 gap-2 sm:grid-cols-2 md:grid-cols-3">
              {roles.map((role) => {
                const checked = selectedRoleCodes.includes(role.code);
                return (
                  <label
                    key={role.id}
                    className="flex cursor-pointer items-center gap-2 rounded-md border border-border px-3 py-2 text-caption"
                  >
                    <input
                      type="checkbox"
                      checked={checked}
                      disabled={!canManageUsers || isReadOnly}
                      onChange={() =>
                        setSelectedRoleCodes((prev) =>
                          checked
                            ? prev.filter((c) => c !== role.code)
                            : [...prev, role.code],
                        )
                      }
                      className="size-4 accent-primary"
                    />
                    <span>{locale === "ar" ? role.nameAr : role.nameEn}</span>
                  </label>
                );
              })}
            </div>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <Field id="valid-from" label={t("validFromLabel")}>
                <Input
                  id="valid-from"
                  type="date"
                  className="num"
                  value={validFrom}
                  onChange={(e) => setValidFrom(e.target.value)}
                />
              </Field>
              <Field id="valid-to" label={t("validToLabel")}>
                <Input
                  id="valid-to"
                  type="date"
                  className="num"
                  value={validTo}
                  onChange={(e) => setValidTo(e.target.value)}
                />
              </Field>
            </div>

            {canManageUsers && !isReadOnly ? (
              <Button type="submit" disabled={assignRoles.isPending}>
                {t("assignRoles")}
              </Button>
            ) : null}
          </form>
        ) : null}
      </Card>

      {activeProject ? (
        <Card className="space-y-4 p-5">
          <div className="flex items-center justify-between gap-2">
            <h2 className="text-h2 text-foreground">
              {t("projectMembersTitle")} ·{" "}
              <span className="num font-mono text-caption text-muted-foreground">
                {activeProject.code}
              </span>
            </h2>
          </div>

          {memberError ? <InfoBanner tone="danger">{memberError}</InfoBanner> : null}

          <div className="divide-y divide-border rounded-md border border-border">
            {members.map((m) => (
              <div
                key={m.userId}
                className="flex flex-wrap items-center justify-between gap-3 px-4 py-3"
              >
                <div>
                  <div className="font-medium text-foreground">
                    {resolveUserName(m.userId)}
                  </div>
                  <div className="text-caption text-muted-foreground">
                    {m.roleCode || "—"}
                  </div>
                </div>
                {canManageMembers && !isReadOnly ? (
                  <div className="flex items-center gap-2">
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() =>
                        patchMember.mutate({
                          userId: m.userId,
                          endedOn: m.isActive ? new Date().toISOString().slice(0, 10) : null,
                        })
                      }
                    >
                      {m.isActive ? t("endMember") : t("reactivateMember")}
                    </Button>
                    <Button
                      size="sm"
                      variant="danger"
                      onClick={() => deleteMember.mutate(m.userId)}
                    >
                      {t("removeMember")}
                    </Button>
                  </div>
                ) : null}
              </div>
            ))}
          </div>

          {canManageMembers && !isReadOnly ? (
            <form onSubmit={handleAddMember} className="grid grid-cols-1 gap-3 border-t border-border pt-4 sm:grid-cols-4">
              <Input
                value={newMemberUserId}
                onChange={(e) => setNewMemberUserId(e.target.value)}
                placeholder="User UUID"
                required
              />
              <Input
                value={newMemberRoles}
                onChange={(e) => setNewMemberRoles(e.target.value)}
                placeholder={t("roleCodesLabel")}
              />
              <Select
                aria-label={t("canSeeCostsLabel")}
                value={newMemberCosts}
                onChange={(e) =>
                  setNewMemberCosts(e.target.value as "inherit" | "yes" | "no")
                }
              >
                <option value="inherit">{t("costInherit")}</option>
                <option value="yes">{t("costYes")}</option>
                <option value="no">{t("costNo")}</option>
              </Select>
              <Button type="submit" disabled={addMember.isPending}>
                {t("addMember")}
              </Button>
            </form>
          ) : null}
        </Card>
      ) : null}
    </div>
  );
}
