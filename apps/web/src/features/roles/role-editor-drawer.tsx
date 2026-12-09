"use client";

import { useState } from "react";
import { AlertCircle, CheckCircle2, Plus, Trash2, X } from "lucide-react";
import { useTranslations } from "next-intl";
import { ApiError } from "@/lib/api/client";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import type {
  PermissionItem,
  RoleLimitInput,
  RolePermissionGrantInput,
  RoleSummary,
} from "./api";
import { useSetRoleLimits, useSetRolePermissions } from "./queries";

interface RoleEditorDrawerProps {
  role: RoleSummary;
  roleDisplayName: string;
  catalogue: PermissionItem[];
  onClose: () => void;
}

function getInitialGrants(role: RoleSummary): Map<string, string> {
  const map = new Map<string, string>();
  for (const entry of role.permissions ?? []) {
    if (typeof entry === "string") {
      map.set(entry, "all");
    } else {
      const code = entry.code ?? entry.permissionCode;
      if (code) {
        map.set(code, "all");
      }
    }
  }
  return map;
}

export function RoleEditorDrawer({
  role,
  roleDisplayName,
  catalogue,
  onClose,
}: RoleEditorDrawerProps) {
  const t = useTranslations("roles");
  const setPermissions = useSetRolePermissions();
  const setLimits = useSetRoleLimits();

  const [tab, setTab] = useState<"permissions" | "limits">("permissions");
  const [grants, setGrants] = useState<Map<string, string>>(() =>
    getInitialGrants(role),
  );
  const [limits, setLimitsState] = useState<RoleLimitInput[]>([]);
  const [dirty, setDirty] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  const togglePermission = (code: string) => {
    setSaved(false);
    setDirty(true);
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

  const setFieldScope = (code: string, scope: string) => {
    setSaved(false);
    setDirty(true);
    setGrants((prev) => {
      const next = new Map(prev);
      next.set(code, scope);
      return next;
    });
  };

  const handleSavePermissions = async () => {
    setError(null);
    setSaved(false);
    const permissions: RolePermissionGrantInput[] = Array.from(
      grants.entries(),
    ).map(([permissionCode, fieldScope]) => ({
      permissionCode,
      fieldScope,
    }));

    try {
      await setPermissions.mutateAsync({
        id: role.id,
        body: { permissions },
      });
      setDirty(false);
      setSaved(true);
    } catch (err) {
      if (err instanceof ApiError) {
        setError(err.problem.detail ?? err.problem.title ?? t("saveError"));
      } else {
        setError(t("saveError"));
      }
    }
  };

  const handleAddLimit = () => {
    setSaved(false);
    setDirty(true);
    setLimitsState((prev) => [
      ...prev,
      { recordType: "purchase_request", maxAmount: 0, currency: "EGP", isUnlimited: false },
    ]);
  };

  const handleSaveLimits = async () => {
    setError(null);
    setSaved(false);
    try {
      await setLimits.mutateAsync({
        id: role.id,
        body: { limits },
      });
      setDirty(false);
      setSaved(true);
    } catch (err) {
      if (err instanceof ApiError) {
        setError(err.problem.detail ?? err.problem.title ?? t("saveError"));
      } else {
        setError(t("saveError"));
      }
    }
  };

  const isSaving = setPermissions.isPending || setLimits.isPending;

  return (
    <Card className="border border-border bg-card p-5">
      <div className="mb-4 flex items-center justify-between gap-3 border-b border-border pb-3">
        <div>
          <h3 className="text-h2 text-foreground">{roleDisplayName}</h3>
          <p className="text-caption text-muted-foreground">{role.code ?? role.id}</p>
        </div>
        <Button
          type="button"
          variant="ghost"
          size="sm"
          aria-label={t("cancel")}
          onClick={onClose}
        >
          <X className="h-4 w-4" aria-hidden="true" />
        </Button>
      </div>

      <div className="mb-4 flex items-center gap-2">
        <Button
          type="button"
          size="sm"
          variant={tab === "permissions" ? "primary" : "outline"}
          onClick={() => {
            setTab("permissions");
            setError(null);
            setSaved(false);
          }}
        >
          {t("permissionsTab")}
        </Button>
        <Button
          type="button"
          size="sm"
          variant={tab === "limits" ? "primary" : "outline"}
          onClick={() => {
            setTab("limits");
            setError(null);
            setSaved(false);
          }}
        >
          {t("limitsTab")}
        </Button>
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

      {tab === "permissions" ? (
        <div className="space-y-3">
          <div className="max-h-80 space-y-2 overflow-y-auto pe-1">
            {catalogue.map((perm) => {
              const code = perm.code ?? "";
              if (!code) return null;
              const checked = grants.has(code);
              const scope = grants.get(code) ?? "all";
              return (
                <div
                  key={code}
                  className="flex items-center justify-between gap-3 rounded-md border border-border px-3 py-2"
                >
                  <label className="flex min-w-0 flex-1 cursor-pointer items-center gap-2.5">
                    <input
                      type="checkbox"
                      checked={checked}
                      onChange={() => togglePermission(code)}
                      className="h-4 w-4 rounded border-border accent-primary"
                    />
                    <span className="truncate text-caption font-medium text-foreground">
                      {perm.name ?? code}
                    </span>
                  </label>

                  {checked ? (
                    <select
                      aria-label={`${code} scope`}
                      value={scope}
                      onChange={(e) => setFieldScope(code, e.target.value)}
                      className="rounded border border-border bg-background px-2 py-1 text-micro text-foreground"
                    >
                      <option value="all">all</option>
                      <option value="project">project</option>
                      <option value="own">own</option>
                    </select>
                  ) : null}
                </div>
              );
            })}
          </div>

          <div className="flex items-center justify-end gap-2 pt-2">
            <Button type="button" variant="outline" size="sm" onClick={onClose}>
              {t("cancel")}
            </Button>
            <Button
              type="button"
              size="sm"
              disabled={!dirty || isSaving}
              onClick={() => void handleSavePermissions()}
            >
              {isSaving ? t("saving") : t("save")}
            </Button>
          </div>
        </div>
      ) : (
        <div className="space-y-3">
          <div className="flex justify-end">
            <Button type="button" variant="outline" size="sm" onClick={handleAddLimit}>
              <Plus className="me-1.5 h-3.5 w-3.5" aria-hidden="true" />
              {t("addLimit")}
            </Button>
          </div>

          {limits.length === 0 ? (
            <p className="py-4 text-center text-caption text-muted-foreground">
              {t("noLimits")}
            </p>
          ) : (
            <div className="space-y-2">
              {limits.map((lim, idx) => (
                <div
                  key={idx}
                  className="grid grid-cols-1 gap-2 rounded-md border border-border p-3 sm:grid-cols-4"
                >
                  <input
                    type="text"
                    value={lim.recordType}
                    onChange={(e) => {
                      setDirty(true);
                      const val = e.target.value;
                      setLimitsState((prev) =>
                        prev.map((item, i) => (i === idx ? { ...item, recordType: val } : item)),
                      );
                    }}
                    placeholder="recordType"
                    className="rounded border border-border bg-background px-2 py-1 text-caption text-foreground"
                  />
                  <input
                    type="number"
                    disabled={lim.isUnlimited}
                    value={lim.maxAmount}
                    onChange={(e) => {
                      setDirty(true);
                      const val = Number(e.target.value);
                      setLimitsState((prev) =>
                        prev.map((item, i) => (i === idx ? { ...item, maxAmount: val } : item)),
                      );
                    }}
                    className="rounded border border-border bg-background px-2 py-1 text-caption text-foreground"
                  />
                  <input
                    type="text"
                    value={lim.currency}
                    onChange={(e) => {
                      setDirty(true);
                      const val = e.target.value;
                      setLimitsState((prev) =>
                        prev.map((item, i) => (i === idx ? { ...item, currency: val } : item)),
                      );
                    }}
                    placeholder="EGP"
                    className="rounded border border-border bg-background px-2 py-1 text-caption text-foreground"
                  />
                  <div className="flex items-center justify-between gap-2">
                    <label className="flex items-center gap-1.5 text-caption text-foreground">
                      <input
                        type="checkbox"
                        checked={lim.isUnlimited}
                        onChange={(e) => {
                          setDirty(true);
                          const checked = e.target.checked;
                          setLimitsState((prev) =>
                            prev.map((item, i) =>
                              i === idx ? { ...item, isUnlimited: checked } : item,
                            ),
                          );
                        }}
                      />
                      {t("unlimited")}
                    </label>
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      onClick={() => {
                        setDirty(true);
                        setLimitsState((prev) => prev.filter((_, i) => i !== idx));
                      }}
                    >
                      <Trash2 className="h-4 w-4 text-danger-700" aria-hidden="true" />
                    </Button>
                  </div>
                </div>
              ))}
            </div>
          )}

          <div className="flex items-center justify-end gap-2 pt-2">
            <Button type="button" variant="outline" size="sm" onClick={onClose}>
              {t("cancel")}
            </Button>
            <Button
              type="button"
              size="sm"
              disabled={!dirty || isSaving}
              onClick={() => void handleSaveLimits()}
            >
              {isSaving ? t("saving") : t("save")}
            </Button>
          </div>
        </div>
      )}
    </Card>
  );
}
