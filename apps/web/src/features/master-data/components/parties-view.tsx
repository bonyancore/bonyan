"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Building2, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  approveParty,
  blockParty,
  createParty,
  deactivateParty,
  reactivateParty,
  unblockParty,
  type PartySummary,
} from "../api";
import { masterDataKeys } from "../keys";
import { useParties } from "../queries";

export function PartiesView() {
  const t = useTranslations("masterDataParties");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const qc = useQueryClient();
  const { push } = useToast();

  const canView = useCan(PERMISSIONS.CORE_PARTY_VIEW);
  const canCreate = useCan(PERMISSIONS.CORE_PARTY_CREATE);
  const canApprove = useCan(PERMISSIONS.CORE_PARTY_APPROVE);
  const canBlock = useCan(PERMISSIONS.CORE_PARTY_BLOCK);
  const canManage = useCan(PERMISSIONS.CORE_PARTY_MANAGE);

  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [createOpen, setCreateOpen] = useState(false);
  const [partyKind, setPartyKind] = useState("company");
  const [countryCode, setCountryCode] = useState("EG");
  const [nameEn, setNameEn] = useState("");
  const [nameAr, setNameAr] = useState("");
  const [roleCode, setRoleCode] = useState("customer");
  const [actionError, setActionError] = useState<string | null>(null);

  const query = useParties();

  const invalidate = () =>
    qc.invalidateQueries({ queryKey: masterDataKeys.parties(tenantId) });

  const createMutation = useMutation({
    mutationFn: () =>
      createParty({
        partyKind,
        countryCode: countryCode.trim().toUpperCase(),
        nameEn: nameEn.trim() || null,
        nameAr: nameAr.trim() || null,
        roles: roleCode ? [roleCode] : null,
      }),
    onSuccess: () => {
      invalidate();
      setCreateOpen(false);
      setNameEn("");
      setNameAr("");
      push(t("createdOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const approveMutation = useMutation({
    mutationFn: ({ id, rowVersion }: { id: string; rowVersion: number }) =>
      approveParty(id, `"${rowVersion}"`),
    onSuccess: () => {
      invalidate();
      push(t("approvedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const blockMutation = useMutation({
    mutationFn: ({ id, rowVersion }: { id: string; rowVersion: number }) =>
      blockParty(id, { scope: "global", reasonCode: "compliance" }, `"${rowVersion}"`),
    onSuccess: () => {
      invalidate();
      push(t("blockedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const unblockMutation = useMutation({
    mutationFn: ({ id, rowVersion }: { id: string; rowVersion: number }) =>
      unblockParty(id, "Reviewed", `"${rowVersion}"`),
    onSuccess: () => {
      invalidate();
      push(t("unblockedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const deactivateMutation = useMutation({
    mutationFn: ({ id, rowVersion }: { id: string; rowVersion: number }) =>
      deactivateParty(id, `"${rowVersion}"`),
    onSuccess: () => {
      invalidate();
      push(t("deactivatedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const reactivateMutation = useMutation({
    mutationFn: ({ id, rowVersion }: { id: string; rowVersion: number }) =>
      reactivateParty(id, `"${rowVersion}"`),
    onSuccess: () => {
      invalidate();
      push(t("reactivatedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const items = useMemo(() => {
    const raw = ((query.data as { data?: PartySummary[] } | undefined)?.data ?? []) as PartySummary[];
    const term = search.trim().toLowerCase();
    return raw.filter((p) => {
      if (statusFilter && p.status !== statusFilter) return false;
      if (!term) return true;
      return (
        p.partyNo.toLowerCase().includes(term) ||
        (p.nameEn ?? "").toLowerCase().includes(term) ||
        (p.nameAr ?? "").toLowerCase().includes(term)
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
          canCreate ? (
            <Button size="sm" onClick={() => setCreateOpen((prev) => !prev)}>
              <Plus className="h-4 w-4" aria-hidden />
              {t("createParty")}
            </Button>
          ) : null
        }
      />

      <InfoBanner tone="info">{t("unsupportedNote")}</InfoBanner>
      <div className="space-y-4">
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

        {createOpen ? (
          <Card className="space-y-3 border-s-4 border-primary p-4">
            <Overline>{t("createParty")}</Overline>
            <div className="grid gap-3 sm:grid-cols-5">
              <Field id="party-kind" label={t("kind")}>
                <Select
                  id="party-kind"
                  value={partyKind}
                  onChange={(e) => setPartyKind(e.target.value)}
                >
                  <option value="company">{t("kindCompany")}</option>
                  <option value="individual">{t("kindIndividual")}</option>
                </Select>
              </Field>
              <Field id="party-role" label={t("role")}>
                <Select
                  id="party-role"
                  value={roleCode}
                  onChange={(e) => setRoleCode(e.target.value)}
                >
                  <option value="customer">{t("roleCustomer")}</option>
                  <option value="supplier">{t("roleSupplier")}</option>
                  <option value="subcontractor">{t("roleSubcontractor")}</option>
                  <option value="consultant">{t("roleConsultant")}</option>
                </Select>
              </Field>
              <Field id="party-country" label={t("countryCode")}>
                <Input
                  id="party-country"
                  maxLength={2}
                  value={countryCode}
                  onChange={(e) => setCountryCode(e.target.value.toUpperCase())}
                />
              </Field>
              <Field id="party-name-en" label={t("nameEn")}>
                <Input
                  id="party-name-en"
                  value={nameEn}
                  onChange={(e) => setNameEn(e.target.value)}
                />
              </Field>
              <Field id="party-name-ar" label={t("nameAr")}>
                <Input
                  id="party-name-ar"
                  value={nameAr}
                  onChange={(e) => setNameAr(e.target.value)}
                />
              </Field>
            </div>
            <div className="flex justify-end gap-2">
              <Button size="sm" variant="ghost" onClick={() => setCreateOpen(false)}>
                {t("cancel")}
              </Button>
              <Button
                size="sm"
                disabled={(!nameEn.trim() && !nameAr.trim()) || createMutation.isPending}
                onClick={() => {
                  setActionError(null);
                  createMutation.mutate();
                }}
              >
                {t("saveParty")}
              </Button>
            </div>
          </Card>
        ) : null}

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
            <option value="blocked">{t("statusBlocked")}</option>
            <option value="inactive">{t("statusInactive")}</option>
          </Select>
        </Card>

        {query.isLoading ? (
          <Card className="h-44 animate-pulse" />
        ) : query.isError ? (
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => query.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(query.error))}</InfoBanner>
        ) : items.length === 0 ? (
          <EmptyState icon={<Building2 className="h-6 w-6" />} title={t("emptyTitle")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("partyNo")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("name")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("kind")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("role")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    <th className="px-3 py-2 text-end font-medium">{t("actions")}</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map((p) => (
                    <tr key={p.id} className="border-b border-border/60 last:border-0">
                      <td className="px-3 py-2 font-medium text-foreground"><span className="num">{p.partyNo}</span></td>
                      <td className="px-3 py-2 text-foreground">
                        {(locale === "ar" ? p.nameAr ?? p.nameEn : p.nameEn ?? p.nameAr) ?? p.partyNo}
                      </td>
                      <td className="px-3 py-2 text-muted-foreground">{p.partyKind}</td>
                      <td className="px-3 py-2 text-muted-foreground">
                        {p.roles.map((r) => r.role).join(", ") || "—"}
                      </td>
                      <td className="px-3 py-2">
                        <StatusChip
                          tone={
                            p.status === "active"
                              ? "ok"
                              : p.status === "blocked"
                                ? "danger"
                                : p.status === "inactive"
                                  ? "neutral"
                                  : "info"
                          }
                        >
                          {p.status}
                        </StatusChip>
                      </td>
                      <td className="px-3 py-2 text-end">
                        <div className="flex justify-end gap-2">
                          {canApprove && p.status === "draft" ? (
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={approveMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                approveMutation.mutate({ id: p.id, rowVersion: p.rowVersion });
                              }}
                            >
                              {t("approve")}
                            </Button>
                          ) : null}
                          {canBlock && p.status === "active" ? (
                            <Button
                              size="sm"
                              variant="ghost"
                              disabled={blockMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                blockMutation.mutate({ id: p.id, rowVersion: p.rowVersion });
                              }}
                            >
                              {t("block")}
                            </Button>
                          ) : null}
                          {canBlock && p.status === "blocked" ? (
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={unblockMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                unblockMutation.mutate({ id: p.id, rowVersion: p.rowVersion });
                              }}
                            >
                              {t("unblock")}
                            </Button>
                          ) : null}
                          {canManage && p.status === "active" ? (
                            <Button
                              size="sm"
                              variant="ghost"
                              disabled={deactivateMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                deactivateMutation.mutate({ id: p.id, rowVersion: p.rowVersion });
                              }}
                            >
                              {t("deactivate")}
                            </Button>
                          ) : null}
                          {canManage && p.status === "inactive" ? (
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={reactivateMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                reactivateMutation.mutate({ id: p.id, rowVersion: p.rowVersion });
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
    </>
  );
}
