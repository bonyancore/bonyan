"use client";

import { useState, type FormEvent } from "react";
import { AlertCircle, CheckCircle2, UserCheck } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { ApiError } from "@/lib/api/client";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { useAssignUserRoles, useRolesList } from "./queries";

export function UserRolesAdmin() {
  const t = useTranslations("roles");
  const locale = useLocale();
  const rolesQuery = useRolesList();
  const assignRoles = useAssignUserRoles();

  const [userId, setUserId] = useState("");
  const [selectedRoleIds, setSelectedRoleIds] = useState<Set<string>>(new Set());
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  const toggleRole = (roleId: string) => {
    setSaved(false);
    setSelectedRoleIds((prev) => {
      const next = new Set(prev);
      if (next.has(roleId)) {
        next.delete(roleId);
      } else {
        next.add(roleId);
      }
      return next;
    });
  };

  const handleSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setError(null);
    setSaved(false);

    if (!userId.trim()) return;

    try {
      await assignRoles.mutateAsync({
        userId: userId.trim(),
        body: {
          roles: Array.from(selectedRoleIds).map((roleCode) => ({
            roleCode,
          })),
        },
      });
      setSaved(true);
    } catch (err) {
      if (err instanceof ApiError) {
        setError(err.problem.detail ?? err.problem.title ?? t("saveError"));
      } else {
        setError(t("saveError"));
      }
    }
  };

  const roles = rolesQuery.data ?? [];

  return (
    <Card className="border border-border bg-card p-6">
      <div className="mb-4 flex items-center gap-2">
        <UserCheck className="h-5 w-5 text-primary" aria-hidden="true" />
        <h2 className="text-h2 text-foreground">{t("userRolesTitle")}</h2>
      </div>

      {error ? (
        <div
          role="alert"
          className="mb-4 flex items-start gap-2 rounded-md border border-danger-700/30 bg-danger-100 p-3 text-caption text-danger-900"
        >
          <AlertCircle className="mt-0.5 h-4 w-4 shrink-0 text-danger-700" aria-hidden="true" />
          <span>{error}</span>
        </div>
      ) : null}

      {saved ? (
        <div
          role="status"
          className="mb-4 flex items-center gap-2 rounded-md border border-ok-600/30 bg-ok-100 p-3 text-caption text-ok-800"
        >
          <CheckCircle2 className="h-4 w-4 shrink-0" aria-hidden="true" />
          <span>{t("savedSuccess")}</span>
        </div>
      ) : null}

      <form onSubmit={handleSubmit} className="space-y-4">
        <div>
          <label
            htmlFor="assign-user-id"
            className="mb-1 block text-caption font-medium text-foreground"
          >
            {t("userIdLabel")}
          </label>
          <input
            id="assign-user-id"
            type="text"
            required
            value={userId}
            onChange={(e) => setUserId(e.target.value)}
            placeholder="00000000-0000-0000-0000-000000000000"
            className="w-full rounded-md border border-border bg-background px-3 py-2 text-ui text-foreground focus:border-primary focus:outline-none"
          />
        </div>

        <div className="space-y-2">
          <p className="text-caption font-medium text-foreground">{t("title")}</p>
          {roles.map((role) => {
            const roleKey = role.code ?? role.id;
            const label =
              locale === "ar"
                ? (role.nameAr ?? role.nameEn ?? role.name ?? role.code ?? role.id)
                : (role.nameEn ?? role.nameAr ?? role.name ?? role.code ?? role.id);
            return (
              <label
                key={role.id}
                className="flex cursor-pointer items-center gap-2.5 rounded-md border border-border px-3 py-2 hover:bg-hover/40"
              >
                <input
                  type="checkbox"
                  checked={selectedRoleIds.has(roleKey)}
                  onChange={() => toggleRole(roleKey)}
                  className="h-4 w-4 rounded border-border accent-primary"
                />
                <span className="text-caption font-medium text-foreground">{label}</span>
              </label>
            );
          })}
        </div>

        <div className="flex justify-end">
          <Button
            type="submit"
            size="sm"
            disabled={assignRoles.isPending || !userId.trim()}
          >
            {assignRoles.isPending ? t("saving") : t("save")}
          </Button>
        </div>
      </form>
    </Card>
  );
}
