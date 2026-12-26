"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, Inbox, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Drawer } from "@/components/ui/drawer";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { ViewSwitch, usePersistedView } from "@/components/ui/view-switch";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useParties } from "@/features/master-data/queries";
import type { PartySummary } from "@/features/master-data/api";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { Link } from "@/i18n/navigation";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { createContract, createGuarantee, listGuarantees, type ContractSummary } from "../api";
import { contractKeys } from "../keys";
import { useContracts } from "../queries";

const STATUSES = ["draft", "signed", "active", "suspended", "completed", "terminated", "closed"] as const;
const CONTRACT_TYPES = ["lump_sum", "remeasured", "unit_rate", "cost_plus"] as const;
const VIEW_OPTIONS = ["board", "table"] as const;

function daysUntil(isoDate: string | null | undefined): number | null {
  if (!isoDate) return null;
  const target = Date.parse(`${isoDate.slice(0, 10)}T00:00:00Z`);
  if (Number.isNaN(target)) return null;
  const now = Date.parse(`${new Date().toISOString().slice(0, 10)}T00:00:00Z`);
  return Math.round((target - now) / (24 * 60 * 60 * 1000));
}

export function ContractsManager() {
  const t = useTranslations("contracts");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user, can } = useAuth();
  const router = useRouter();
  const qc = useQueryClient();
  const { push } = useToast();
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();

  const [view, setView] = usePersistedView("contracts-manager", VIEW_OPTIONS, "table");
  const [statusFilter, setStatusFilter] = useState<string>("");
  const [createOpen, setCreateOpen] = useState(false);
  const [clientPartyId, setClientPartyId] = useState("");
  const [contractTitle, setContractTitle] = useState("");
  const [contractType, setContractType] = useState<string>("lump_sum");
  const [currency, setCurrency] = useState(activeProject?.contractCurrency ?? "SAR");
  const [externalRef, setExternalRef] = useState("");
  const [contractValue, setContractValue] = useState("");
  const [startDate, setStartDate] = useState("");
  const [completionDate, setCompletionDate] = useState("");
  const [createError, setCreateError] = useState<string | null>(null);

  const query = useContracts(activeProjectId ?? undefined, statusFilter || undefined);
  const canCreate = can(PERMISSIONS.CONTRACTS_CONTRACT_CREATE);
  const canViewGuarantees = can(PERMISSIONS.CONTRACTS_GUARANTEE_VIEW);
  const canManageGuarantees = can(PERMISSIONS.CONTRACTS_GUARANTEE_MANAGE);
  const partiesQuery = useParties();
  const tenantId = user?.tenantId;
  const guaranteesQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "guarantees", activeProjectId ?? ""),
    queryFn: ({ signal }) => listGuarantees({ projectId: activeProjectId ?? undefined }, signal),
    enabled: Boolean(tenantId && activeProjectId && canViewGuarantees),
  });

  const [guaranteeOpen, setGuaranteeOpen] = useState(false);
  const [gContractId, setGContractId] = useState("");
  const [gType, setGType] = useState("performance");
  const [gBankPartyId, setGBankPartyId] = useState("");
  const [gBankRef, setGBankRef] = useState("");
  const [gAmount, setGAmount] = useState("");
  const [gIssueDate, setGIssueDate] = useState(new Date().toISOString().slice(0, 10));
  const [gExpiryDate, setGExpiryDate] = useState("");
  const [gReduces, setGReduces] = useState(false);
  const [gError, setGError] = useState<string | null>(null);

  const createGuaranteeMutation = useMutation({
    mutationFn: () =>
      createGuarantee({
        contractId: gContractId,
        guaranteeType: gType,
        bankPartyId: gBankPartyId,
        bankRef: gBankRef.trim(),
        amount: Number(gAmount),
        issueDate: gIssueDate,
        expiryDate: gExpiryDate,
        reducesWithAdvance: gReduces,
      }),
    onSuccess: () => {
      setGuaranteeOpen(false);
      setGError(null);
      setGBankRef("");
      setGAmount("");
      void guaranteesQuery.refetch();
    },
    onError: (err) => setGError(tErrors(resolveErrorKey(err))),
  });

  const parties = useMemo(() => {
    const raw = (partiesQuery.data as { data?: PartySummary[] } | undefined)?.data;
    return Array.isArray(raw) ? raw : [];
  }, [partiesQuery.data]);

  const createMutation = useMutation({
    mutationFn: () =>
      createContract({
        projectId: activeProjectId!,
        clientPartyId,
        title: contractTitle.trim(),
        contractType,
        currency: (currency.trim() || activeProject?.contractCurrency || "SAR").toUpperCase(),
        externalRef: externalRef.trim() || null,
        version: {
          contractValue: contractValue.trim() ? Number(contractValue) : undefined,
          startDate: startDate || undefined,
          completionDate: completionDate || undefined,
        },
      }),
    onSuccess: (created) => {
      setCreateOpen(false);
      setClientPartyId("");
      setContractTitle("");
      setExternalRef("");
      setContractValue("");
      setStartDate("");
      setCompletionDate("");
      setCreateError(null);
      push(t("contractCreatedOk"), "ok");
      void qc.invalidateQueries({ queryKey: contractKeys.all(tenantId) });
      if (created?.id) {
        router.push(`/contracts/${created.id}`);
      }
    },
    onError: (err) => setCreateError(tErrors(resolveErrorKey(err))),
  });

  const items = useMemo(() => query.data ?? [], [query.data]);

  const openCreateDrawer = () => {
    setCurrency(activeProject?.contractCurrency ?? "SAR");
    setCreateError(null);
    setCreateOpen(true);
  };

  if (!activeProjectId) {
    return (
      <>
        <PageHeader
          title={t("title")}
          subtitle={t("subtitle")}
          breadcrumbs={[{ label: nav("home"), href: "/dashboard" }, { label: t("title") }]}
          actions={can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_VIEW) ? (
            <Button size="sm" variant="outline" onClick={() => router.push("/contracts/payment-applications")}>{t("openPaymentApplications")}</Button>
          ) : null}
        />
        <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />
      </>
    );
  }

  return (
    <>
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        breadcrumbs={[{ label: nav("home"), href: "/dashboard" }, { label: t("title") }]}
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <ViewSwitch
              ariaLabel={t("viewLabel")}
              value={view}
              onChange={setView}
              options={[
                { value: "board", label: t("viewCards") },
                { value: "table", label: t("viewTable") },
              ]}
            />
            {can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_VIEW) ? (
              <Button size="sm" variant="outline" onClick={() => router.push("/contracts/payment-applications")}>{t("openPaymentApplications")}</Button>
            ) : null}
            {canCreate ? (
              <Button size="sm" onClick={openCreateDrawer}>
                <Plus className="size-4" aria-hidden />
                {t("newContract")}
              </Button>
            ) : null}
          </div>
        }
      />

      <Drawer
        open={createOpen}
        onOpenChange={setCreateOpen}
        title={t("newContractTitle")}
        closeLabel={tCommon("cancel")}
        size="md"
        footer={
          <div className="flex items-center gap-2">
            <Button size="sm" variant="outline" onClick={() => setCreateOpen(false)}>
              {tCommon("cancel")}
            </Button>
            <Button
              size="sm"
              disabled={!clientPartyId || !contractTitle.trim() || createMutation.isPending}
              onClick={() => createMutation.mutate()}
            >
              {tCommon("save")}
            </Button>
          </div>
        }
      >
        <div className="space-y-4">
          {createError ? <InfoBanner tone="danger">{createError}</InfoBanner> : null}
          <Field id="contract-new-party" label={t("clientParty")} required>
            <Select
              id="contract-new-party"
              value={clientPartyId}
              onChange={(e) => setClientPartyId(e.target.value)}
            >
              <option value="">{t("selectClientParty")}</option>
              {parties.map((party) => (
                <option key={party.id} value={party.id}>
                  {(locale === "ar" ? party.nameAr ?? party.nameEn : party.nameEn ?? party.nameAr) ?? party.partyNo}
                </option>
              ))}
            </Select>
          </Field>
          <Field id="contract-new-title" label={t("titleField")} required>
            <Input
              id="contract-new-title"
              value={contractTitle}
              onChange={(e) => setContractTitle(e.target.value)}
            />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="contract-new-type" label={t("contractType")}>
              <Select
                id="contract-new-type"
                value={contractType}
                onChange={(e) => setContractType(e.target.value)}
              >
                {CONTRACT_TYPES.map((type) => (
                  <option key={type} value={type}>{type}</option>
                ))}
              </Select>
            </Field>
            <Field id="contract-new-currency" label={t("currency")} required>
              <Input
                id="contract-new-currency"
                value={currency}
                onChange={(e) => setCurrency(e.target.value)}
                dir="ltr"
              />
            </Field>
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="contract-new-value" label={t("contractValue")}>
              <Input
                id="contract-new-value"
                type="number"
                className="num"
                value={contractValue}
                onChange={(e) => setContractValue(e.target.value)}
              />
            </Field>
            <Field id="contract-new-ref" label={t("externalRef")}>
              <Input
                id="contract-new-ref"
                value={externalRef}
                onChange={(e) => setExternalRef(e.target.value)}
              />
            </Field>
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="contract-new-start" label={t("effectiveStart")}>
              <Input
                id="contract-new-start"
                type="date"
                value={startDate}
                onChange={(e) => setStartDate(e.target.value)}
              />
            </Field>
            <Field id="contract-new-completion" label={t("effectiveCompletion")}>
              <Input
                id="contract-new-completion"
                type="date"
                value={completionDate}
                onChange={(e) => setCompletionDate(e.target.value)}
              />
            </Field>
          </div>
        </div>
      </Drawer>

      <div className="space-y-4">
        <div className="flex flex-wrap items-end gap-3">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="contract-status">{t("status")}</label>
            <select id="contract-status" className="h-9 rounded border px-2" value={statusFilter} onChange={(e) => setStatusFilter(e.target.value)}>
              <option value="">{t("allStatuses")}</option>
              {STATUSES.map((status) => <option key={status} value={status}>{status}</option>)}
            </select>
          </div>
        </div>

        {query.isLoading ? (
          <div className="space-y-2" role="status" aria-live="polite">{[0, 1, 2].map((i) => <Card key={i} className="h-20 animate-pulse" />)}</div>
        ) : query.isError ? (
          <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
            <div className="flex items-center gap-2 text-ui text-danger-900">
              <AlertTriangle className="h-4 w-4" />
              <span role="alert">{tErrors(resolveErrorKey(query.error))}</span>
            </div>
            <Button variant="outline" size="sm" onClick={() => query.refetch()}>{t("retry")}</Button>
          </Card>
        ) : items.length === 0 ? (
          <EmptyState icon={<Inbox className="h-6 w-6" />} title={t("emptyTitle")} description={t("emptyBody")} />
        ) : view === "board" ? (
          <div className="grid gap-3 md:grid-cols-2 lg:grid-cols-3">
            {items.map((item: ContractSummary) => (
              <Link
                key={item.id}
                href={`/contracts/${item.id}`}
                className="flex flex-col gap-2 rounded-md border border-border bg-card p-4 transition-shadow hover:shadow-hover"
              >
                <div className="flex items-center justify-between gap-2">
                  <span className="num text-caption font-semibold text-ink-700">{item.contractNumber}</span>
                  <StatusChip tone={item.status === "active" || item.status === "signed" ? "ok" : item.status === "terminated" ? "danger" : "neutral"}>
                    {item.status}
                  </StatusChip>
                </div>
                <p className="text-ui font-semibold text-foreground">{item.title}</p>
                <div className="mt-1 flex flex-wrap items-center justify-between gap-2 border-t border-border/60 pt-2 text-caption text-muted-foreground">
                  <span className="num font-medium text-foreground">
                    {item.currentContractValue !== null ? formatCurrency(item.currentContractValue, item.currency, { locale, numerals }) : "—"}
                  </span>
                  <span className="num">
                    {item.signedDate ? formatDateValue(item.signedDate, { locale, numerals, dateStyle: "short" }) : "—"}
                  </span>
                </div>
              </Link>
            ))}
          </div>
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full min-w-[900px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("contractNumber")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("titleField")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("status")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("currency")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("contractValue")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("signedDate")}</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map((item: ContractSummary) => (
                    <tr key={item.id} className="cursor-pointer border-b border-border last:border-0 hover:bg-hover" onClick={() => router.push(`/contracts/${item.id}`)} tabIndex={0} onKeyDown={(e) => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); router.push(`/contracts/${item.id}`); } }}>
                      <td className="px-4 py-3 font-medium text-foreground">{item.contractNumber}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.title}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.status}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.currency}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.currentContractValue !== null ? formatCurrency(item.currentContractValue, item.currency, { locale, numerals }) : "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{item.signedDate ? formatDateValue(item.signedDate, { locale, numerals, dateStyle: "short" }) : "—"}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        )}

        {canViewGuarantees ? (
          <Card className="space-y-3 p-5">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2">
                <h2 className="text-h2 font-semibold text-foreground">{t("guaranteesTitle")}</h2>
                <span className="num text-caption text-ink-600">{guaranteesQuery.data?.length ?? 0}</span>
              </div>
              {canManageGuarantees ? (
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setGContractId(items[0]?.id ?? "");
                    setGError(null);
                    setGuaranteeOpen(true);
                  }}
                >
                  <Plus className="h-4 w-4" />
                  {t("newGuarantee")}
                </Button>
              ) : null}
            </div>
            {(guaranteesQuery.data?.length ?? 0) === 0 ? (
              <p className="text-caption text-muted-foreground">{t("guaranteeNotFound")}</p>
            ) : (
            <ul className="divide-y text-ui">
              {(guaranteesQuery.data ?? []).map((g) => (
                <li key={g.id} className="flex flex-wrap items-center justify-between gap-2 py-2.5">
                  <div>
                    <Link
                      href={`/contracts/guarantees/${g.id}`}
                      className="num font-medium text-primary hover:underline"
                    >
                      {g.bankRef}
                    </Link>
                    <span className="ms-2 text-caption text-ink-700">{g.guaranteeType}</span>
                  </div>
                  <div className="flex items-center gap-3">
                    <span className="num text-caption">
                      {g.amount != null ? formatCurrency(g.amount, g.currency ?? "", { locale, numerals }) : "—"}
                    </span>
                    <span className="num text-caption text-ink-600">{g.expiryDate}</span>
                    {(() => {
                      const days = daysUntil(g.expiryDate);
                      if (days == null) return null;
                      return (
                        <StatusChip tone={days < 0 ? "danger" : days <= 30 ? "warn" : "info"}>
                          {days < 0 ? t("guaranteeExpired") : t("guaranteeDaysLeft", { days })}
                        </StatusChip>
                      );
                    })()}
                  </div>
                </li>
              ))}
            </ul>
            )}
          </Card>
        ) : null}
      </div>

      <Drawer
        open={guaranteeOpen}
        onOpenChange={setGuaranteeOpen}
        title={t("newGuaranteeTitle")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={() => setGuaranteeOpen(false)}>
              {tCommon("cancel")}
            </Button>
            <Button
              disabled={
                createGuaranteeMutation.isPending ||
                !gContractId ||
                !gBankPartyId ||
                !gBankRef.trim() ||
                !gAmount ||
                !gIssueDate ||
                !gExpiryDate
              }
              onClick={() => createGuaranteeMutation.mutate()}
            >
              {t("newGuarantee")}
            </Button>
          </div>
        }
      >
        <div className="space-y-3">
          {gError ? <InfoBanner tone="danger">{gError}</InfoBanner> : null}
          <Field id="g-new-contract" label={t("selectContract")} required>
            <Select id="g-new-contract" value={gContractId} onChange={(e) => setGContractId(e.target.value)}>
              <option value="">{t("selectContract")}</option>
              {items.map((c) => (
                <option key={c.id} value={c.id}>{c.contractNumber} — {c.title}</option>
              ))}
            </Select>
          </Field>
          <Field id="g-new-type" label={t("guaranteeType")}>
            <Select id="g-new-type" value={gType} onChange={(e) => setGType(e.target.value)}>
              <option value="performance">performance</option>
              <option value="advance">advance</option>
              <option value="bid">bid</option>
              <option value="retention">retention</option>
            </Select>
          </Field>
          <Field id="g-new-bank" label={t("selectBankParty")} required>
            <Select id="g-new-bank" value={gBankPartyId} onChange={(e) => setGBankPartyId(e.target.value)}>
              <option value="">{t("selectBankParty")}</option>
              {parties.map((party) => (
                <option key={party.id} value={party.id}>
                  {(locale === "ar" ? party.nameAr ?? party.nameEn : party.nameEn ?? party.nameAr) ?? party.partyNo}
                </option>
              ))}
            </Select>
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="g-new-ref" label={t("bankRef")} required>
              <Input id="g-new-ref" value={gBankRef} onChange={(e) => setGBankRef(e.target.value)} />
            </Field>
            <Field id="g-new-amount" label={t("amount")} required>
              <Input id="g-new-amount" type="number" className="num" value={gAmount} onChange={(e) => setGAmount(e.target.value)} />
            </Field>
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="g-new-issue" label={t("issueDate")} required>
              <Input id="g-new-issue" type="date" value={gIssueDate} onChange={(e) => setGIssueDate(e.target.value)} />
            </Field>
            <Field id="g-new-expiry" label={t("expiryDate")} required>
              <Input id="g-new-expiry" type="date" value={gExpiryDate} onChange={(e) => setGExpiryDate(e.target.value)} />
            </Field>
          </div>
          <label className="flex items-center gap-2 text-ui">
            <input type="checkbox" checked={gReduces} onChange={(e) => setGReduces(e.target.checked)} />
            {t("reducesWithAdvance")}
          </label>
        </div>
      </Drawer>
    </>
  );
}
