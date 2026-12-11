"use client";

import { useEffect, useMemo, useState } from "react";
import { useSearchParams } from "next/navigation";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { buttonVariants } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { EmptyState } from "@/components/ui/empty-state";
import { Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatTile } from "@/components/ui/stat-tile";
import { StatusChip } from "@/components/ui/status-chip";
import { Link, usePathname, useRouter } from "@/i18n/navigation";
import { ApiError } from "@/lib/api/client";
import { resolveErrorKey } from "@/lib/api/errors";
import type { TenantSummaryDto } from "./api";
import { OPERATOR_PERMISSIONS, canOperate } from "./permissions";
import { useOperatorSession, usePlans, useTenants } from "./queries";
import { OperatorRetryButton } from "./retry-button";
import {
  getTenantStatus,
  useTenantStatusMap,
  type TenantStatus,
} from "./status-maps";

const STATUS_FILTERS: (TenantStatus | "all")[] = [
  "all",
  "active",
  "trial",
  "provisioning",
  "suspended",
];

export function TenantsConsole() {
  const t = useTranslations("operator");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const router = useRouter();
  const pathname = usePathname();
  const searchParams = useSearchParams();

  const { data: session } = useOperatorSession();
  const operatorId = session?.operatorId ?? "";
  const canCreate = canOperate(session, OPERATOR_PERMISSIONS.tenantCreate);

  const { data: tenants = [], isLoading, isError, error, refetch } = useTenants(operatorId);
  const { data: plans = [] } = usePlans(operatorId);
  const statusMap = useTenantStatusMap();

  const [search, setSearch] = useState(() => searchParams.get("q") ?? "");
  const [statusFilter, setStatusFilter] = useState<string>(
    () => searchParams.get("status") ?? "all",
  );
  const [planFilter, setPlanFilter] = useState<string>(
    () => searchParams.get("plan") ?? "all",
  );
  const [sort, setSort] = useState<string>(() => searchParams.get("sort") ?? "name");

  useEffect(() => {
    const params = new URLSearchParams();
    if (search.trim()) params.set("q", search.trim());
    if (statusFilter !== "all") params.set("status", statusFilter);
    if (planFilter !== "all") params.set("plan", planFilter);
    if (sort !== "name") params.set("sort", sort);
    const query = params.toString();
    router.replace(query ? `${pathname}?${query}` : pathname, { scroll: false });
  }, [search, statusFilter, planFilter, sort, pathname, router]);

  const planNames = useMemo(() => {
    const map = new Map<string, string>();
    for (const plan of plans) {
      map.set(plan.code, locale === "ar" ? plan.nameAr : plan.nameEn);
    }
    return map;
  }, [plans, locale]);

  const counts = useMemo(() => {
    const result: Record<TenantStatus, number> = {
      active: 0,
      trial: 0,
      provisioning: 0,
      suspended: 0,
      unknown: 0,
    };
    for (const tenant of tenants) {
      result[getTenantStatus(tenant.status)] += 1;
    }
    return result;
  }, [tenants]);

  const filtered = useMemo(() => {
    const query = search.trim().toLowerCase();
    const rows = tenants.filter((tenant) => {
      if (statusFilter !== "all" && getTenantStatus(tenant.status) !== statusFilter) {
        return false;
      }
      if (planFilter !== "all" && tenant.planCode !== planFilter) {
        return false;
      }
      if (!query) return true;
      return (
        tenant.code.toLowerCase().includes(query) ||
        (tenant.nameAr ?? "").toLowerCase().includes(query) ||
        (tenant.nameEn ?? "").toLowerCase().includes(query)
      );
    });
    return [...rows].sort((left, right) => {
      if (sort === "status") {
        return getTenantStatus(left.status).localeCompare(getTenantStatus(right.status));
      }
      const leftName = (locale === "ar" ? left.nameAr || left.nameEn : left.nameEn || left.nameAr) || left.code;
      const rightName = (locale === "ar" ? right.nameAr || right.nameEn : right.nameEn || right.nameAr) || right.code;
      return leftName.localeCompare(rightName, locale);
    });
  }, [tenants, search, statusFilter, planFilter, sort, locale]);

  const columns: DataTableColumn<TenantSummaryDto>[] = [
    {
      key: "company",
      header: t("colCompany"),
      render: (tenant) => (
        <div>
          <div className="font-semibold text-foreground">
            {(locale === "ar" ? tenant.nameAr || tenant.nameEn : tenant.nameEn || tenant.nameAr) ||
              tenant.code}
          </div>
          <div className="num font-mono text-caption text-muted-foreground">{tenant.code}</div>
        </div>
      ),
    },
    {
      key: "plan",
      header: t("colPlan"),
      render: (tenant) => (
        <div className="flex flex-col items-start gap-1">
          <span className="text-ui">{planNames.get(tenant.planCode) ?? tenant.planCode}</span>
          <span className="num font-mono text-caption text-muted-foreground">{tenant.planCode}</span>
        </div>
      ),
    },
    {
      key: "status",
      header: t("colStatus"),
      render: (tenant) => {
        const status = getTenantStatus(tenant.status);
        return <StatusChip tone={statusMap[status].tone}>{statusMap[status].label}</StatusChip>;
      },
    },
  ];

  const isForbidden = error instanceof ApiError && error.status === 403;

  const setStatus = (status: TenantStatus | "all") => setStatusFilter(status);

  const tile = (
    status: TenantStatus,
    label: string,
    hint: string | undefined,
    tone: "default" | "ok" | "info" | "warn" | "danger",
  ) => (
    <button type="button" onClick={() => setStatus(status)} className="min-w-0 text-start">
      <StatTile
        label={label}
        value={counts[status]}
        hint={hint}
        tone={tone}
        className="transition-colors hover:bg-hover"
      />
    </button>
  );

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
              <Link href="/operator/tenants/new" className={buttonVariants()}>
                {t("newTenant")}
              </Link>
            ) : null
          }
        />
      </div>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        {tile("active", t("activeCountLabel"), t("trialHint", { count: counts.trial }), "ok")}
        {tile("trial", t("trialCountLabel"), undefined, "info")}
        {tile("provisioning", t("statusProvisioning"), undefined, "warn")}
        {tile("suspended", t("suspendedCountLabel"), undefined, "danger")}
      </div>

      <Card className="space-y-4 p-4">
        <div className="flex flex-wrap items-center gap-3">
          <div className="min-w-60 flex-1">
            <Input
              aria-label={t("searchPlaceholder")}
              placeholder={t("searchPlaceholder")}
              value={search}
              onChange={(event) => setSearch(event.target.value)}
            />
          </div>
          <Select
            aria-label={t("colStatus")}
            value={statusFilter}
            onChange={(event) => setStatusFilter(event.target.value)}
            className="w-44"
          >
            {STATUS_FILTERS.map((status) => (
              <option key={status} value={status}>
                {status === "all" ? t("statusAll") : statusMap[status].label}
              </option>
            ))}
          </Select>
          <Select
            aria-label={t("colPlan")}
            value={planFilter}
            onChange={(event) => setPlanFilter(event.target.value)}
            className="w-44"
          >
            <option value="all">{t("planAll")}</option>
            {plans.map((plan) => (
              <option key={plan.code} value={plan.code}>
                {locale === "ar" ? plan.nameAr : plan.nameEn}
              </option>
            ))}
          </Select>
          <Select
            aria-label={t("sortLabel")}
            value={sort}
            onChange={(event) => setSort(event.target.value)}
            className="w-44"
          >
            <option value="name">{t("sortName")}</option>
            <option value="status">{t("sortStatus")}</option>
          </Select>
        </div>

        <div className="num font-mono text-caption text-muted-foreground">
          {t("resultsCount", { count: filtered.length })}
        </div>

        {isForbidden ? (
          <InfoBanner tone="danger" title={t("forbiddenTitle")}>
            {tErrors(resolveErrorKey(error))}
          </InfoBanner>
        ) : isError ? (
          <InfoBanner
            tone="danger"
            title={t("loadErrorTitle")}
            action={<OperatorRetryButton error={error} onRetry={() => refetch()} />}
          >
            {tErrors(resolveErrorKey(error))}
          </InfoBanner>
        ) : (
          <DataTable
            columns={columns}
            rows={filtered}
            getRowKey={(tenant) => tenant.id}
            loading={isLoading}
            caption={t("tenantsTitle")}
            onRowClick={(tenant) => router.push(`/operator/tenants/${tenant.id}`)}
            emptyState={
              <EmptyState
                title={t("emptyTenants")}
                description={t("emptyTenantsDescription")}
                action={
                  canCreate ? (
                    <Link href="/operator/tenants/new" className={buttonVariants()}>
                      {t("newTenant")}
                    </Link>
                  ) : null
                }
              />
            }
          />
        )}
      </Card>

      <section className="space-y-3">
        <h2 className="text-h2 font-semibold text-foreground">{t("howItWorks")}</h2>
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
          <Card className="space-y-2 p-4">
            <div className="flex items-center gap-2">
              <div className="size-2 rounded-full bg-warn-600" aria-hidden />
              <h3 className="text-ui font-semibold text-foreground">{t("statusLocked")}</h3>
            </div>
            <p className="text-caption text-muted-foreground">{t("howLocked")}</p>
          </Card>
          <Card className="space-y-2 p-4">
            <div className="flex items-center gap-2">
              <div className="size-2 rounded-full bg-info-600" aria-hidden />
              <h3 className="text-ui font-semibold text-foreground">{t("statusReadOnly")}</h3>
            </div>
            <p className="text-caption text-muted-foreground">{t("howReadOnly")}</p>
          </Card>
        </div>
      </section>
    </div>
  );
}
