"use client";

import { useMemo, useState, type FormEvent } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { SearchX, Users } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCanTenant } from "@/features/authorization";
import { useRoles } from "@/features/roles/queries";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { inviteUser, listUsers, resendInvitation, type UserListItemDto } from "./api";

export function UsersAdmin() {
  const t = useTranslations("roles");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { push } = useToast();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  // User management is tenant-wide; do not hide it behind project member roles.
  const canManage = useCanTenant(PERMISSIONS.USER_MANAGE);
  const qc = useQueryClient();

  const { data: users = [], isLoading, isError, error, refetch } = useQuery({
    queryKey: tenantQueryKey(tenantId, "users", "list"),
    queryFn: ({ signal }) => listUsers(signal),
    enabled: Boolean(tenantId),
  });

  const [search, setSearch] = useState("");
  const [email, setEmail] = useState("");
  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [selectedRoles, setSelectedRoles] = useState<string[]>([]);
  const [inviteError, setInviteError] = useState<string | null>(null);
  const { data: roles = [] } = useRoles();
  const assignableRoles = roles.filter((role) => role.isAssignable);

  const filtered = useMemo(() => {
    const query = search.trim().toLowerCase();
    if (!query) return users;
    return users.filter((user) =>
      [user.email, user.fullNameAr, user.fullNameEn, user.id]
        .filter(Boolean)
        .some((value) => String(value).toLowerCase().includes(query)),
    );
  }, [users, search]);

  const invite = useMutation({
    mutationFn: () =>
      inviteUser({
        email: email.trim(),
        fullNameAr: nameAr.trim() || null,
        fullNameEn: nameEn.trim() || null,
        locale: "ar",
        roleCodes: selectedRoles,
      }),
    onSuccess: () => {
      setEmail("");
      setNameAr("");
      setNameEn("");
      setSelectedRoles([]);
      void qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "users", "list") });
      push(t("savedSuccess"), "ok");
    },
    onError: (err) => setInviteError(tErrors(resolveErrorKey(err))),
  });

  const resend = useMutation({
    mutationFn: (id: string) => resendInvitation(id),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "users", "list") });
      push(t("savedSuccess"), "ok");
    },
  });

  const handleInvite = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setInviteError(null);
    if (selectedRoles.length === 0) {
      setInviteError(t("selectRoleRequired"));
      return;
    }
    invite.mutate();
  };

  const displayName = (user: UserListItemDto) =>
    locale === "ar"
      ? user.fullNameAr ?? user.fullNameEn ?? user.email
      : user.fullNameEn ?? user.fullNameAr ?? user.email;

  const columns: DataTableColumn<UserListItemDto>[] = [
    {
      key: "user",
      header: t("colUser"),
      render: (user) => (
        <div className="min-w-0">
          <div className="truncate font-medium text-foreground">{displayName(user)}</div>
          <div className="num text-caption text-muted-foreground">
            {t("createdAtLabel")}: {user.createdAt.slice(0, 10)}
          </div>
        </div>
      ),
    },
    {
      key: "email",
      header: t("colEmail"),
      render: (user) => <span className="text-caption">{user.email}</span>,
    },
    {
      key: "roles",
      header: t("colRoles"),
      render: (user) => (
        <div className="flex flex-wrap gap-1.5">
          {user.roles.length === 0 ? <span className="text-muted-foreground">—</span> : null}
          {user.roles.map((role) => (
            <StatusChip key={role} tone="neutral">
              {role}
            </StatusChip>
          ))}
        </div>
      ),
    },
    {
      key: "status",
      header: t("colStatus"),
      render: (user) => (
        <StatusChip tone={user.status.toLowerCase() === "active" ? "ok" : "neutral"}>
          {user.status}
        </StatusChip>
      ),
    },
    {
      key: "actions",
      header: t("colActions"),
      align: "end",
      render: (user) =>
        canManage ? (
          <Button
            size="sm"
            variant="outline"
            onClick={() => resend.mutate(user.id)}
            disabled={resend.isPending}
          >
            {t("resendInvitation")}
          </Button>
        ) : null,
    },
  ];

  return (
    <div className="space-y-6">
      <Card className="space-y-4 p-5">
        <Field id="user-search" label={t("searchUsers")} className="w-full sm:max-w-xs">
          <Input
            id="user-search"
            type="search"
            placeholder={t("searchUsers")}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
        </Field>
        {isError ? (
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => refetch()}>{t("retry")}</Button>}>
            {tErrors(resolveErrorKey(error))}
          </InfoBanner>
        ) : null}
        {!isLoading && !isError && users.length === 0 ? (
          <EmptyState
            icon={<Users className="size-8" aria-hidden />}
            title={t("usersEmptyTitle")}
            description={t("usersEmptyDescription")}
          />
        ) : (
          <>
            <div className="space-y-3 md:hidden">
              {isLoading
                ? Array.from({ length: 3 }).map((_, index) => (
                    <div key={index} className="h-24 animate-pulse rounded-md bg-sand-200" />
                  ))
                : filtered.length === 0
                  ? null
                  : filtered.map((user) => (
                      <div
                        key={user.id}
                        className="space-y-2 rounded-md border border-border p-3"
                      >
                        <div className="flex items-start justify-between gap-2">
                          <div className="min-w-0">
                            <div className="truncate font-medium text-foreground">
                              {displayName(user)}
                            </div>
                            <div className="truncate text-caption text-muted-foreground">
                              {user.email}
                            </div>
                          </div>
                          <StatusChip
                            tone={user.status.toLowerCase() === "active" ? "ok" : "neutral"}
                          >
                            {user.status}
                          </StatusChip>
                        </div>
                        <div className="flex flex-wrap gap-1.5">
                          {user.roles.map((role) => (
                            <StatusChip key={role} tone="neutral">
                              {role}
                            </StatusChip>
                          ))}
                        </div>
                        {canManage ? (
                          <Button
                            size="sm"
                            variant="outline"
                            onClick={() => resend.mutate(user.id)}
                            disabled={resend.isPending}
                          >
                            {t("resendInvitation")}
                          </Button>
                        ) : null}
                      </div>
                    ))}
            </div>
            {!isLoading && filtered.length === 0 ? (
              <EmptyState
                icon={<SearchX className="size-8" aria-hidden />}
                title={t("noMatchesTitle")}
                description={t("noMatchesDescription")}
                action={
                  <Button variant="outline" onClick={() => setSearch("")}>
                    {t("clearSearch")}
                  </Button>
                }
              />
            ) : (
              <div className="hidden md:block">
                <DataTable
                  columns={columns}
                  rows={filtered}
                  getRowKey={(user) => user.id}
                  loading={isLoading}
                  caption={t("usersListTitle")}
                  emptyState={
                    <EmptyState
                      icon={<SearchX className="size-8" aria-hidden />}
                      title={t("noMatchesTitle")}
                      description={t("noMatchesDescription")}
                      action={
                        <Button variant="outline" onClick={() => setSearch("")}>
                          {t("clearSearch")}
                        </Button>
                      }
                    />
                  }
                />
              </div>
            )}
          </>
        )}
      </Card>

      {canManage ? (
        <Card className="space-y-4 p-5">
          <h2 className="text-h2 text-foreground">{t("inviteUser")}</h2>
          {inviteError ? <InfoBanner tone="danger">{inviteError}</InfoBanner> : null}
          <form onSubmit={handleInvite} className="space-y-4">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
              <Field id="invite-email" label={t("userEmailLabel")} required>
                <Input
                  id="invite-email"
                  type="email"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  required
                />
              </Field>
              <Field id="invite-name-ar" label={t("userFullNameArLabel")}>
                <Input
                  id="invite-name-ar"
                  value={nameAr}
                  onChange={(e) => setNameAr(e.target.value)}
                />
              </Field>
              <Field id="invite-name-en" label={t("userFullNameEnLabel")}>
                <Input
                  id="invite-name-en"
                  value={nameEn}
                  onChange={(e) => setNameEn(e.target.value)}
                />
              </Field>
            </div>
            <div className="space-y-2">
              <div className="text-caption font-medium text-foreground">{t("userRolesLabel")}</div>
              <div className="flex flex-wrap gap-3">
                {assignableRoles.map((role) => {
                  const checked = selectedRoles.includes(role.code);
                  return (
                    <label key={role.code} className="flex items-center gap-2 text-caption">
                      <input
                        type="checkbox"
                        checked={checked}
                        onChange={() =>
                          setSelectedRoles((prev) =>
                            checked
                              ? prev.filter((code) => code !== role.code)
                              : [...prev, role.code],
                          )
                        }
                      />
                      <span>{locale === "ar" ? role.nameAr : role.nameEn}</span>
                    </label>
                  );
                })}
              </div>
            </div>
            <div className="flex items-end">
              <Button type="submit" disabled={invite.isPending || !email.trim()}>
                {invite.isPending ? t("inviting") : t("inviteUser")}
              </Button>
            </div>
          </form>
        </Card>
      ) : null}
    </div>
  );
}