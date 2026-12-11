"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "@/i18n/navigation";
import { PageHeader } from "@/components/shell/page-header";
import { Card } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { Tabs, Tab, TabProvider } from "@/components/ui/tabs";
import { resolveErrorKey } from "@/lib/api/errors";
import { OPERATOR_PERMISSIONS, canOperate } from "./permissions";
import { useOperatorSession, useTenantDetail } from "./queries";
import { getTenantStatus, useTenantStatusMap } from "./status-maps";
import { TenantModulesTab } from "./tabs/tenant-modules";
import { TenantOverviewTab } from "./tabs/tenant-overview";
import { TenantPlanTab } from "./tabs/tenant-plan";
import { TenantProvisioningTab } from "./tabs/tenant-provisioning";

const TABS = ["overview", "provisioning", "modules", "plan"] as const;
type DetailTab = (typeof TABS)[number];

export function TenantDetailPage({
  tenantId,
  initialTab = "overview",
}: {
  tenantId: string;
  initialTab?: string;
}) {
  const t = useTranslations("operator");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const router = useRouter();

  const { data: session } = useOperatorSession();
  const operatorId = session?.operatorId ?? "";
  const canRetry = canOperate(session, OPERATOR_PERMISSIONS.tenantCreate);
  const canChange = canOperate(session, OPERATOR_PERMISSIONS.entitlementGrant);

  const { data: detail, isLoading, isError, error, refetch } = useTenantDetail(operatorId, tenantId);
  const statusMap = useTenantStatusMap();

  const [activeTab, setActiveTab] = useState<DetailTab>(
    TABS.includes(initialTab as DetailTab) ? (initialTab as DetailTab) : "overview",
  );
  const panelRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    panelRef.current?.focus();
  }, [activeTab]);

  const handleTabChange = useCallback(
    (tab: string) => {
      if (!TABS.includes(tab as DetailTab)) return;
      setActiveTab(tab as DetailTab);
      router.replace(`/operator/tenants/${tenantId}?tab=${tab}`, { scroll: false });
    },
    [router, tenantId],
  );

  if (isLoading) {
    return (
      <div className="space-y-6">
        <div className="h-8 w-48 animate-pulse rounded bg-hover" />
        <Card className="h-64 animate-pulse" />
      </div>
    );
  }

  if (isError || !detail) {
    return (
      <div className="space-y-4">
        <Button size="sm" variant="ghost" onClick={() => router.push("/operator/tenants")}>
          {t("backToTenants")}
        </Button>
        <InfoBanner
          tone="danger"
          title={t("loadErrorTitle")}
          action={
            <Button size="sm" variant="outline" onClick={() => refetch()}>
              {t("retryAction")}
            </Button>
          }
        >
          {tErrors(resolveErrorKey(error))}
        </InfoBanner>
      </div>
    );
  }

  const title =
    (locale === "ar" ? detail.nameAr || detail.nameEn : detail.nameEn || detail.nameAr) ||
    detail.code;
  const status = getTenantStatus(detail.status);

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="num font-mono text-caption text-muted-foreground">
          {t("consoleTitle")} / {t("navTenants")} / {detail.code}
        </div>
        <PageHeader
          title={title}
          subtitle={`${detail.code} · ${detail.planCode} · ${detail.baseCurrency}`}
          action={
            <StatusChip tone={statusMap[status].tone}>{statusMap[status].label}</StatusChip>
          }
        />
      </div>

      <TabProvider value={activeTab} onValueChange={handleTabChange}>
        <Tabs value={activeTab} onValueChange={handleTabChange} label={t("tenantTabsLabel")}>
          <Tab value="overview" label={t("tabOverview")} />
          <Tab value="provisioning" label={t("tabProvisioning")} />
          <Tab value="modules" label={t("tabModules")} />
          <Tab value="plan" label={t("tabPlan")} />
        </Tabs>
      </TabProvider>

      <div ref={panelRef} tabIndex={-1} role="tabpanel" className="outline-none">
        {activeTab === "overview" ? <TenantOverviewTab detail={detail} /> : null}
        {activeTab === "provisioning" ? (
          <TenantProvisioningTab
            operatorId={operatorId}
            tenantId={tenantId}
            detail={detail}
            canRetry={canRetry}
          />
        ) : null}
        {activeTab === "modules" ? (
          <TenantModulesTab
            operatorId={operatorId}
            detail={detail}
          />
        ) : null}
        {activeTab === "plan" ? (
          <TenantPlanTab
            operatorId={operatorId}
            tenantId={tenantId}
            detail={detail}
            canChange={canChange}
          />
        ) : null}
      </div>
    </div>
  );
}
