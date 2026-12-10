"use client";

import { useState, type FormEvent } from "react";
import { useLocale } from "next-intl";
import { Trash2, UserPlus, Users } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { PageHeader } from "@/components/shell/page-header";
import { ApiError } from "@/lib/api/client";
import type { ProjectMemberItem } from "../api";
import { useProjectMembers } from "../queries";
import { useAssignProjectMember, useRemoveProjectMember } from "../mutations";

export function ProjectMembersManager({ projectId }: { projectId: string }) {
  const locale = useLocale();
  const isAr = locale === "ar";

  const membersQuery = useProjectMembers(projectId);
  const assignMutation = useAssignProjectMember(projectId);
  const removeMutation = useRemoveProjectMember(projectId);

  const [userId, setUserId] = useState("");
  const [roleCode, setRoleCode] = useState("project_manager");
  const [validationError, setValidationError] = useState<string | null>(null);

  const rawData = membersQuery.data?.data as
    | ProjectMemberItem[]
    | { items?: ProjectMemberItem[]; members?: ProjectMemberItem[] }
    | undefined;
  const members = Array.isArray(rawData)
    ? rawData
    : rawData?.items ?? rawData?.members ?? [];

  const UUID_RE =
    /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

  async function handleAssign(e: FormEvent) {
    e.preventDefault();
    const trimmed = userId.trim();
    if (!UUID_RE.test(trimmed)) {
      setValidationError(
        isAr
          ? "معرّف المستخدم يجب أن يكون بصيغة UUID صحيحة"
          : "User ID must be a valid UUID",
      );
      return;
    }
    setValidationError(null);
    await assignMutation.mutateAsync({
      userId: trimmed,
      roleCodes: roleCode.trim() ? [roleCode.trim()] : [],
    } as never);
    setUserId("");
  }

  const errorMessage =
    validationError ??
    (assignMutation.error instanceof ApiError
      ? assignMutation.error.problem.detail ?? assignMutation.error.message
      : assignMutation.error instanceof Error
        ? assignMutation.error.message
        : null);

  return (
    <div className="space-y-6 p-6">
      <PageHeader
        title={isAr ? "أعضاء المشروع" : "Project Members"}
        subtitle={
          isAr
            ? "تعيين المستخدمين وإدارة صلاحيات الوصول للمشروع"
            : "Assign users and manage project-level membership"
        }
      />

      <Card className="p-5">
        <form onSubmit={handleAssign} className="space-y-4">
          {errorMessage ? (
            <div className="rounded-lg border border-[var(--danger)]/30 bg-[var(--danger)]/10 p-3 text-sm text-[var(--danger)]">
              {errorMessage}
            </div>
          ) : null}

          <div className="flex flex-wrap items-end gap-3">
            <label className="flex-1 min-w-[220px] space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">
                {isAr ? "معرّف المستخدم (UUID) *" : "User ID (UUID) *"}
              </span>
              <input
                required
                value={userId}
                onChange={(e) => setUserId(e.target.value)}
                placeholder="00000000-0000-0000-0000-000000000000"
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 font-mono text-xs"
              />
            </label>

            <label className="w-56 space-y-1 text-sm">
              <span className="font-medium text-[var(--ink)]">
                {isAr ? "الدور" : "Role"}
              </span>
              <input
                value={roleCode}
                onChange={(e) => setRoleCode(e.target.value)}
                className="h-10 w-full rounded-lg border border-[var(--line)] bg-[var(--surface)] px-3 text-sm"
              />
            </label>

            <Button type="submit" disabled={assignMutation.isPending} className="gap-2">
              <UserPlus className="h-4 w-4" />
              {assignMutation.isPending
                ? isAr
                  ? "جارٍ التعيين..."
                  : "Assigning..."
                : isAr
                  ? "تعيين عضو"
                  : "Assign Member"}
            </Button>
          </div>
        </form>
      </Card>

      {membersQuery.isLoading ? (
        <div className="space-y-3">
          {Array.from({ length: 3 }).map((_, i) => (
            <Card key={i} className="h-16 animate-pulse" />
          ))}
        </div>
      ) : membersQuery.isError ? (
        <Card className="p-8 text-center">
          <p className="text-sm text-[var(--danger)]">
            {membersQuery.error instanceof Error
              ? membersQuery.error.message
              : isAr
                ? "تعذر تحميل الأعضاء"
                : "Failed to load members"}
          </p>
          <Button variant="outline" className="mt-4" onClick={() => membersQuery.refetch()}>
            {isAr ? "إعادة المحاولة" : "Retry"}
          </Button>
        </Card>
      ) : members.length === 0 ? (
        <Card className="p-8 text-center">
          <Users className="mx-auto h-8 w-8 text-[var(--ink-3)]" />
          <p className="mt-2 text-sm text-[var(--ink-2)]">
            {isAr ? "لا يوجد أعضاء معيّنون لهذا المشروع بعد" : "No members assigned to this project yet"}
          </p>
        </Card>
      ) : (
        <div className="space-y-2">
          {members.map((m) => (
            <Card key={m.userId} className="flex flex-wrap items-center justify-between gap-3 p-4">
              <div>
                <div className="font-medium text-[var(--ink)]">
                  {m.displayName || m.email || m.userId}
                </div>
                <div className="font-mono text-xs text-[var(--ink-3)]">{m.userId}</div>
              </div>
              <div className="flex items-center gap-2">
                {m.roleCode ? <Chip>{m.roleCode}</Chip> : null}
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => removeMutation.mutate(m.userId)}
                  disabled={removeMutation.isPending}
                  className="gap-1.5 text-[var(--danger)]"
                >
                  <Trash2 className="h-3.5 w-3.5" />
                  {isAr ? "إزالة" : "Remove"}
                </Button>
              </div>
            </Card>
          ))}
        </div>
      )}
    </div>
  );
}
