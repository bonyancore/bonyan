"use client";

import { useMemo, useState, type FormEvent } from "react";
import * as Dialog from "@radix-ui/react-dialog";
import { X } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatTile } from "@/components/ui/stat-tile";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { resolveErrorKey } from "@/lib/api/errors";
import type { TenantSummaryDto } from "./api";
import {
  useCreateTenant,
  useOperatorSession,
  usePlans,
  useTenants,
} from "./queries";
import { TenantDrawer } from "./tenant-drawer";
import { OperatorRetryButton } from "./retry-button";

export function TenantsConsole() {
  const t = useTranslations("operator");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { push } = useToast();

  const { data: session } = useOperatorSession();
  const operatorId = session?.operatorId ?? "";
  const canCreate = Boolean(
    session?.permissions.includes("operator.tenant.create") ||
      session?.roles.includes("super_admin") ||
      session?.roles.includes("operator_sales"),
  );
  const canGrant = Boolean(
    session?.permissions.includes("operator.entitlement.grant") ||
      session?.roles.includes("super_admin") ||
      session?.roles.includes("operator_sales"),
  );

  const { data: tenants = [], isLoading, isError, error, refetch } = useTenants(operatorId);
  const { data: plans = [] } = usePlans(operatorId);
  const createTenant = useCreateTenant(operatorId);

  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("all");
  const [selectedTenantId, setSelectedTenantId] = useState<string | null>(null);
  const [createOpen, setCreateOpen] = useState(false);

  const [code, setCode] = useState("");
  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [planCode, setPlanCode] = useState("starter");
  const [adminEmail, setAdminEmail] = useState("");
  const [adminNameAr, setAdminNameAr] = useState("");
  const [createError, setCreateError] = useState<string | null>(null);

  const activeCount = tenants.filter((x) => x.status === "Active").length;
  const trialCount = tenants.filter((x) => x.status === "Trial").length;
  const restrictedCount = tenants.filter(
    (x) => x.status === "ReadOnly" || x.status === "Suspended",
  ).length;

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    return tenants.filter((item) => {
      if (statusFilter !== "all" && item.status !== statusFilter) {
        return false;
      }
      if (!q) return true;
      return (
        item.code.toLowerCase().includes(q) ||
        (item.nameAr ?? "").toLowerCase().includes(q) ||
        (item.nameEn ?? "").toLowerCase().includes(q)
      );
    });
  }, [tenants, search, statusFilter]);

  const handleCreate = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setCreateError(null);
    try {
      await createTenant.mutateAsync({
        code: code.trim(),
        nameAr: nameAr.trim() || null,
        nameEn: nameEn.trim() || null,
        planCode,
        adminEmail: adminEmail.trim(),
        adminFullNameAr: adminNameAr.trim() || null,
        baseCurrency: "SAR",
        timeZone: "Asia/Riyadh",
        defaultLocale: "ar",
        countryCode: "SA",
      });
      push(t("tenantCreated"), "ok");
      setCreateOpen(false);
      setCode("");
      setNameAr("");
      setNameEn("");
      setAdminEmail("");
      setAdminNameAr("");
    } catch (err) {
      setCreateError(tErrors(resolveErrorKey(err)));
    }
  };

  const columns: DataTableColumn<TenantSummaryDto>[] = [
    {
      key: "company",
      header: t("colCompany"),
      render: (item) => (
        <div>
          <div className="font-semibold text-foreground">
            {(locale === "ar" ? item.nameAr || item.nameEn : item.nameEn || item.nameAr) ||
              item.code}
          </div>
          <div className="num font-mono text-caption text-muted-foreground">{item.code}</div>
        </div>
      ),
    },
    {
      key: "plan",
      header: t("colPlan"),
      render: (item) => <StatusChip tone="neutral">{item.planCode}</StatusChip>,
    },
    {
      key: "status",
      header: t("colStatus"),
      render: (item) => {
        const tone =
          item.status === "Active"
            ? "ok"
            : item.status === "Trial"
              ? "info"
              : item.status === "ReadOnly" || item.status === "Suspended"
                ? "danger"
                : "warn";
        const label =
          item.status === "Active"
            ? t("statusActive")
            : item.status === "Trial"
              ? t("statusTrial")
              : item.status === "ReadOnly"
                ? t("statusReadOnly")
                : item.status === "Suspended"
                  ? t("statusSuspended")
                  : item.status;
        return <StatusChip tone={tone}>{label}</StatusChip>;
      },
    },
  ];

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="num font-mono text-caption text-muted-foreground">
          {t("consoleTitle")} / {t("navTenants")}
        </div>
        <PageHeader
          title={t("tenantsTitle")}
          subtitle={t("tenantsSubtitle")}
          action={
            canCreate ? (
              <Button
                onClick={() => {
                  createTenant.resetIdempotencyKey();
                  setCreateError(null);
                  setCreateOpen(true);
                }}
              >
                {t("newTenant")}
              </Button>
            ) : null
          }
        />
      </div>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
        <StatTile
          label={t("activeCountLabel")}
          value={activeCount}
          hint={t("trialHint", { count: trialCount })}
          tone="ok"
        />
        <StatTile
          label={t("readOnlyCountLabel")}
          value={restrictedCount}
          tone={restrictedCount > 0 ? "danger" : "default"}
        />
      </div>

      <Card className="space-y-4 p-4">
        <div className="flex flex-wrap items-center gap-3">
          <div className="min-w-60 flex-1">
            <Input
              placeholder={t("searchPlaceholder")}
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
          </div>
          <Select
            aria-label={t("colStatus")}
            value={statusFilter}
            onChange={(e) => setStatusFilter(e.target.value)}
            className="w-44"
          >
            <option value="all">{t("statusAll")}</option>
            <option value="Active">{t("statusActive")}</option>
            <option value="Trial">{t("statusTrial")}</option>
            <option value="ReadOnly">{t("statusReadOnly")}</option>
            <option value="Suspended">{t("statusSuspended")}</option>
          </Select>
        </div>

        {isError ? (
          <InfoBanner
            tone="danger"
            action={<OperatorRetryButton error={error} onRetry={() => refetch()} />}
          >
            {tErrors(resolveErrorKey(error))}
          </InfoBanner>
        ) : (
          <DataTable
            columns={columns}
            rows={filtered}
            getRowKey={(r) => r.id}
            loading={isLoading}
            onRowClick={(r) => setSelectedTenantId(r.id)}
            emptyState={
              <EmptyState
                title={t("emptyTenants")}
                action={
                  canCreate ? (
                    <Button
                      onClick={() => {
                        createTenant.resetIdempotencyKey();
                        setCreateError(null);
                        setCreateOpen(true);
                      }}
                    >
                      {t("newTenant")}
                    </Button>
                  ) : null
                }
              />
            }
          />
        )}
      </Card>

      <details className="rounded-lg border border-border bg-card p-4">
        <summary className="cursor-pointer font-semibold text-foreground">
          {t("howItWorks")}
        </summary>
        <div className="mt-3 grid grid-cols-1 gap-3 md:grid-cols-3">
          <InfoBanner tone="info">{t("howLocked")}</InfoBanner>
          <InfoBanner tone="warn">{t("howReadOnly")}</InfoBanner>
          <InfoBanner tone="info">{t("howSupport")}</InfoBanner>
        </div>
      </details>

      <TenantDrawer
        operatorId={operatorId}
        tenantId={selectedTenantId}
        canGrant={canGrant}
        canCreate={canCreate}
        open={Boolean(selectedTenantId)}
        onOpenChange={(open) => {
          if (!open) setSelectedTenantId(null);
        }}
      />

      <Dialog.Root open={createOpen} onOpenChange={setCreateOpen}>
        <Dialog.Portal>
          <Dialog.Overlay className="fixed inset-0 z-50 bg-ink-950/40 backdrop-blur-[1px]" />
          <Dialog.Content className="fixed start-1/2 top-1/2 z-50 w-[calc(100%-2rem)] max-w-lg -translate-x-1/2 -translate-y-1/2 rounded-lg bg-card p-6 text-card-foreground shadow-lg outline-none rtl:translate-x-1/2">
            <div className="flex items-start justify-between gap-4">
              <Dialog.Title className="text-h2 text-foreground">
                {t("createTenantTitle")}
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
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <Field id="t-code" label={t("codeLabel")} required>
                  <Input
                    id="t-code"
                    value={code}
                    onChange={(e) => setCode(e.target.value)}
                    required
                  />
                </Field>
                <Field id="t-plan" label={t("planLabel")} required>
                  <Select
                    id="t-plan"
                    value={planCode}
                    onChange={(e) => setPlanCode(e.target.value)}
                  >
                    {plans.length > 0 ? (
                      plans.map((p) => (
                        <option key={p.code} value={p.code}>
                          {locale === "ar" ? p.nameAr : p.nameEn}
                        </option>
                      ))
                    ) : (
                      <option value="starter">starter</option>
                    )}
                  </Select>
                </Field>
              </div>
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <Field id="t-name-ar" label={t("nameArLabel")} required>
                  <Input
                    id="t-name-ar"
                    value={nameAr}
                    onChange={(e) => setNameAr(e.target.value)}
                    required
                  />
                </Field>
                <Field id="t-name-en" label={t("nameEnLabel")}>
                  <Input
                    id="t-name-en"
                    value={nameEn}
                    onChange={(e) => setNameEn(e.target.value)}
                  />
                </Field>
              </div>
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <Field id="t-admin-email" label={t("adminEmailLabel")} required>
                  <Input
                    id="t-admin-email"
                    type="email"
                    value={adminEmail}
                    onChange={(e) => setAdminEmail(e.target.value)}
                    required
                  />
                </Field>
                <Field id="t-admin-name" label={t("adminNameArLabel")}>
                  <Input
                    id="t-admin-name"
                    value={adminNameAr}
                    onChange={(e) => setAdminNameAr(e.target.value)}
                  />
                </Field>
              </div>
              <div className="flex justify-end gap-2 pt-2">
                <Button variant="outline" onClick={() => setCreateOpen(false)}>
                  {tCommon("cancel")}
                </Button>
                <Button type="submit" disabled={createTenant.isPending}>
                  {t("createSubmit")}
                </Button>
              </div>
            </form>
          </Dialog.Content>
        </Dialog.Portal>
      </Dialog.Root>
    </div>
  );
}
