"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useQuery } from "@tanstack/react-query";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { PolicyCard } from "@/components/ui/policy-card";
import { useAuthStore } from "@/features/auth/store";
import { PERMISSIONS, useCanTenant } from "@/features/authorization";
import { useModuleReadOnly } from "@/features/entitlements";
import { useActiveProject } from "@/features/projects/active-project";
import { fetchRoles, type RoleSummary } from "@/features/roles/api";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { PolicyDrawer } from "./policy-drawer";
import { formatPolicySentence, formatPolicyTitle } from "./policy-sentence";
import { useApprovalPolicies } from "./queries";
import { SimulateDialog } from "./simulate-dialog";
import type { ApprovalPolicyDto } from "./types";

export function ApprovalsPolicies() {
  const t = useTranslations("approvals");
  const tNav = useTranslations("nav");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const numerals = useAuthStore((s) => s.user?.numerals ?? null);
  const { activeProject } = useActiveProject();
  // Approval policies are tenant-level, so the project role narrowing must not hide this action.
  const canManage = useCanTenant(PERMISSIONS.APPROVAL_POLICY_MANAGE);
  const isReadOnly = useModuleReadOnly();

  const { data: policies = [], isLoading, isError, error, refetch } = useApprovalPolicies();

  const { data: roles = [] } = useQuery({
    queryKey: tenantQueryKey(tenantId, "roles", "for-approvals"),
    queryFn: ({ signal }) => fetchRoles(signal),
    enabled: Boolean(tenantId),
    staleTime: 5 * 60 * 1000,
  });

  const [drawerOpen, setDrawerOpen] = useState(false);
  const [simulateOpen, setSimulateOpen] = useState(false);

  const roleMap = useMemo(() => {
    const map = new Map<string, RoleSummary>();
    for (const r of roles) {
      if (r.code) {
        map.set(r.code, r);
      }
    }
    return map;
  }, [roles]);

  const { activePolicies, draftPolicies } = useMemo(() => {
    const sortFn = (a: ApprovalPolicyDto, b: ApprovalPolicyDto) => {
      const rtCmp = a.recordType.localeCompare(b.recordType);
      if (rtCmp !== 0) {
        return rtCmp;
      }
      return a.minAmount - b.minAmount;
    };
    const sorted = [...policies].sort(sortFn);
    return {
      activePolicies: sorted.filter((p) => p.isActive),
      draftPolicies: sorted.filter((p) => !p.isActive),
    };
  }, [policies]);

  const renderPolicyCard = (policy: ApprovalPolicyDto) => {
    const isDraft = !policy.isActive;
    const statusLabel = isDraft
      ? t("draftStatus")
      : t("activeStatus", { code: policy.code });
    const title = formatPolicyTitle({
      recordType: policy.recordType,
      minAmount: policy.minAmount,
      maxAmount: policy.maxAmount,
      locale,
      numerals,
      t,
    });
    const sentence = formatPolicySentence(policy.steps, locale, t, roleMap);

    return (
      <PolicyCard
        key={policy.id}
        statusLabel={statusLabel}
        statusTone={isDraft ? "warn" : "ok"}
        title={title}
        sentence={sentence}
      />
    );
  };

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="flex items-center gap-1.5 text-caption text-muted-foreground">
          <span>{tNav("system")}</span>
          {activeProject?.code ? (
            <>
              <span>/</span>
              <span className="num font-mono">{activeProject.code}</span>
            </>
          ) : null}
        </div>
        <PageHeader
          title={t("title")}
          subtitle={t("subtitle")}
          action={
            canManage && !isReadOnly ? (
              <Button onClick={() => setDrawerOpen(true)}>{t("newPolicy")}</Button>
            ) : null
          }
        />
      </div>

      {isLoading ? (
        <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
          {Array.from({ length: 4 }).map((_, idx) => (
            <Card key={idx} className="h-44 animate-pulse bg-card p-5" />
          ))}
        </div>
      ) : isError ? (
        <InfoBanner
          tone="danger"
          action={
            <Button size="sm" variant="outline" onClick={() => refetch()}>
              {tCommon("retry")}
            </Button>
          }
        >
          {tErrors(resolveErrorKey(error))}
        </InfoBanner>
      ) : policies.length === 0 ? (
        <EmptyState
          title={t("emptyTitle")}
          description={t("emptyDescription")}
          action={
            canManage && !isReadOnly ? (
              <Button onClick={() => setDrawerOpen(true)}>{t("newPolicy")}</Button>
            ) : null
          }
        />
      ) : (
        <div className="space-y-6">
          {activePolicies.length > 0 ? (
            <section className="space-y-3" aria-labelledby="active-policies-heading">
              <h2
                id="active-policies-heading"
                className="text-overline font-semibold text-ink-600"
              >
                {t("activeSection")}
              </h2>
              <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
                {activePolicies.map(renderPolicyCard)}
              </div>
            </section>
          ) : null}

          {draftPolicies.length > 0 ? (
            <section className="space-y-3" aria-labelledby="draft-policies-heading">
              <h2
                id="draft-policies-heading"
                className="text-overline font-semibold text-ink-600"
              >
                {t("draftsSection")}
              </h2>
              <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
                {draftPolicies.map(renderPolicyCard)}
              </div>
            </section>
          ) : null}
        </div>
      )}

      <InfoBanner
        tone="warn"
        action={
          <Button variant="outline" size="sm" onClick={() => setSimulateOpen(true)}>
            {t("simulateButton")}
          </Button>
        }
      >
        {t("bannerText")}
      </InfoBanner>

      <PolicyDrawer open={drawerOpen} onOpenChange={setDrawerOpen} />

      <SimulateDialog open={simulateOpen} onOpenChange={setSimulateOpen} />
    </div>
  );
}
