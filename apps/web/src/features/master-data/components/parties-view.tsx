"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Building2, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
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
  addPartyBankAccount,
  addPartyContact,
  addPartyRole,
  approveParty,
  blockParty,
  createParty,
  deactivateParty,
  reactivateParty,
  unblockParty,
  updateParty,
  verifyPartyBankAccount,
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

  const [editTarget, setEditTarget] = useState<PartySummary | null>(null);
  const [editNameEn, setEditNameEn] = useState("");
  const [editNameAr, setEditNameAr] = useState("");
  const [editCity, setEditCity] = useState("");
  const [editGov, setEditGov] = useState("");
  const [editNotes, setEditNotes] = useState("");

  const [roleTarget, setRoleTarget] = useState<PartySummary | null>(null);
  const [newRole, setNewRole] = useState("supplier");

  const [contactTarget, setContactTarget] = useState<PartySummary | null>(null);
  const [contactName, setContactName] = useState("");
  const [contactEmail, setContactEmail] = useState("");
  const [contactPhone, setContactPhone] = useState("");

  const [bankTarget, setBankTarget] = useState<PartySummary | null>(null);
  const [bankName, setBankName] = useState("");
  const [bankAccountName, setBankAccountName] = useState("");
  const [bankCurrency, setBankCurrency] = useState("SAR");
  const [bankIban, setBankIban] = useState("");

  const [verifyBankTarget, setVerifyBankTarget] = useState<PartySummary | null>(null);
  const [verifyBankId, setVerifyBankId] = useState("");
  const [verifyMethod, setVerifyMethod] = useState("micro_deposit");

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

  const updateMutation = useMutation({
    mutationFn: (p: PartySummary) =>
      updateParty(
        p.id,
        {
          nameEn: editNameEn.trim() || null,
          nameAr: editNameAr.trim() || null,
          city: editCity.trim() || null,
          governorate: editGov.trim() || null,
          notes: editNotes.trim() || null,
        },
        `"${p.rowVersion}"`,
      ),
    onSuccess: () => {
      setEditTarget(null);
      invalidate();
      push(t("updatedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const addRoleMutation = useMutation({
    mutationFn: (p: PartySummary) => addPartyRole(p.id, newRole),
    onSuccess: () => {
      setRoleTarget(null);
      invalidate();
      push(t("roleAddedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const addContactMutation = useMutation({
    mutationFn: (p: PartySummary) =>
      addPartyContact(p.id, {
        fullName: contactName.trim(),
        contactType: "primary",
        isPrimary: true,
        email: contactEmail.trim() || null,
        phone: contactPhone.trim() || null,
        language: locale,
      }),
    onSuccess: () => {
      setContactTarget(null);
      setContactName("");
      setContactEmail("");
      setContactPhone("");
      push(t("contactAddedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const addBankMutation = useMutation({
    mutationFn: (p: PartySummary) =>
      addPartyBankAccount(p.id, {
        bankName: bankName.trim(),
        accountName: bankAccountName.trim(),
        currency: bankCurrency.trim() || "SAR",
        iban: bankIban.trim() || null,
        isPrimary: true,
      }),
    onSuccess: () => {
      setBankTarget(null);
      setBankName("");
      setBankAccountName("");
      setBankIban("");
      push(t("bankAddedOk"), "ok");
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const verifyBankMutation = useMutation({
    mutationFn: (p: PartySummary) =>
      verifyPartyBankAccount(p.id, verifyBankId.trim(), verifyMethod),
    onSuccess: () => {
      setVerifyBankTarget(null);
      setVerifyBankId("");
      push(t("bankVerifiedOk"), "ok");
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
                          {canManage ? (
                            <>
                              <Button
                                size="sm"
                                variant="outline"
                                onClick={() => {
                                  setEditNameEn(p.nameEn ?? "");
                                  setEditNameAr(p.nameAr ?? "");
                                  setEditCity(p.city ?? "");
                                  setEditGov(p.governorate ?? "");
                                  setEditNotes("");
                                  setEditTarget(p);
                                }}
                              >
                                {t("editParty")}
                              </Button>
                              <Button size="sm" variant="ghost" onClick={() => setRoleTarget(p)}>
                                {t("addRole")}
                              </Button>
                              <Button size="sm" variant="ghost" onClick={() => setContactTarget(p)}>
                                {t("addContact")}
                              </Button>
                              <Button size="sm" variant="ghost" onClick={() => setBankTarget(p)}>
                                {t("addBankAccount")}
                              </Button>
                              <Button size="sm" variant="ghost" onClick={() => { setVerifyBankId(""); setVerifyBankTarget(p); }}>
                                {t("verifyBank")}
                              </Button>
                            </>
                          ) : null}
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

      <Drawer
        open={Boolean(editTarget)}
        onOpenChange={(open) => !open && setEditTarget(null)}
        title={t("editParty")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={() => setEditTarget(null)}>
              {tCommon("cancel")}
            </Button>
            <Button disabled={updateMutation.isPending} onClick={() => editTarget && updateMutation.mutate(editTarget)}>
              {tCommon("save")}
            </Button>
          </div>
        }
      >
        <div className="space-y-3">
          <Field id="party-edit-en" label={t("nameEn")}>
            <Input id="party-edit-en" value={editNameEn} onChange={(e) => setEditNameEn(e.target.value)} />
          </Field>
          <Field id="party-edit-ar" label={t("nameAr")}>
            <Input id="party-edit-ar" value={editNameAr} onChange={(e) => setEditNameAr(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="party-edit-city" label={t("city")}>
              <Input id="party-edit-city" value={editCity} onChange={(e) => setEditCity(e.target.value)} />
            </Field>
            <Field id="party-edit-gov" label={t("governorate")}>
              <Input id="party-edit-gov" value={editGov} onChange={(e) => setEditGov(e.target.value)} />
            </Field>
          </div>
          <Field id="party-edit-notes" label={t("notes")}>
            <Textarea id="party-edit-notes" value={editNotes} onChange={(e) => setEditNotes(e.target.value)} />
          </Field>
        </div>
      </Drawer>

      <ConfirmDialog
        open={Boolean(roleTarget)}
        onOpenChange={(open) => !open && setRoleTarget(null)}
        title={t("addRole")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={addRoleMutation.isPending}
        onConfirm={() => roleTarget && addRoleMutation.mutate(roleTarget)}
      >
        <Field id="party-add-role" label={t("role")}>
          <Select id="party-add-role" value={newRole} onChange={(e) => setNewRole(e.target.value)}>
            <option value="customer">{t("roleCustomer")}</option>
            <option value="supplier">{t("roleSupplier")}</option>
            <option value="subcontractor">{t("roleSubcontractor")}</option>
            <option value="consultant">{t("roleConsultant")}</option>
          </Select>
        </Field>
      </ConfirmDialog>

      <ConfirmDialog
        open={Boolean(contactTarget)}
        onOpenChange={(open) => !open && setContactTarget(null)}
        title={t("addContact")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={addContactMutation.isPending}
        disabled={!contactName.trim()}
        onConfirm={() => contactTarget && addContactMutation.mutate(contactTarget)}
      >
        <div className="space-y-3">
          <Field id="party-contact-name" label={t("fullName")} required>
            <Input id="party-contact-name" value={contactName} onChange={(e) => setContactName(e.target.value)} />
          </Field>
          <Field id="party-contact-email" label={t("email")}>
            <Input id="party-contact-email" dir="ltr" value={contactEmail} onChange={(e) => setContactEmail(e.target.value)} />
          </Field>
          <Field id="party-contact-phone" label={t("phone")}>
            <Input id="party-contact-phone" dir="ltr" value={contactPhone} onChange={(e) => setContactPhone(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={Boolean(bankTarget)}
        onOpenChange={(open) => !open && setBankTarget(null)}
        title={t("addBankAccount")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={addBankMutation.isPending}
        disabled={!bankName.trim() || !bankAccountName.trim()}
        onConfirm={() => bankTarget && addBankMutation.mutate(bankTarget)}
      >
        <div className="space-y-3">
          <Field id="party-bank-name" label={t("bankName")} required>
            <Input id="party-bank-name" value={bankName} onChange={(e) => setBankName(e.target.value)} />
          </Field>
          <Field id="party-bank-acc" label={t("accountName")} required>
            <Input id="party-bank-acc" value={bankAccountName} onChange={(e) => setBankAccountName(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="party-bank-curr" label={t("currency")}>
              <Input id="party-bank-curr" dir="ltr" value={bankCurrency} onChange={(e) => setBankCurrency(e.target.value)} />
            </Field>
            <Field id="party-bank-iban" label={t("iban")}>
              <Input id="party-bank-iban" dir="ltr" value={bankIban} onChange={(e) => setBankIban(e.target.value)} />
            </Field>
          </div>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={Boolean(verifyBankTarget)}
        onOpenChange={(open) => !open && setVerifyBankTarget(null)}
        title={t("verifyBank")}
        confirmLabel={t("verifyBank")}
        cancelLabel={tCommon("cancel")}
        loading={verifyBankMutation.isPending}
        disabled={!verifyBankId.trim()}
        onConfirm={() => verifyBankTarget && verifyBankMutation.mutate(verifyBankTarget)}
      >
        <div className="space-y-3">
          <Field id="party-vbank-id" label={t("bankAccountId")} required>
            <Input id="party-vbank-id" dir="ltr" value={verifyBankId} onChange={(e) => setVerifyBankId(e.target.value)} />
          </Field>
          <Field id="party-vbank-method" label={t("verificationMethod")}>
            <Select id="party-vbank-method" value={verifyMethod} onChange={(e) => setVerifyMethod(e.target.value)}>
              <option value="micro_deposit">micro_deposit</option>
              <option value="bank_letter">bank_letter</option>
              <option value="callback">callback</option>
            </Select>
          </Field>
        </div>
      </ConfirmDialog>
    </>
  );
}
