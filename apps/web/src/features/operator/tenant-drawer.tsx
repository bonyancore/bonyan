"use client";

import { useState, type FormEvent } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { Drawer } from "@/components/ui/drawer";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import type { ModuleEntitlementDto } from "@/features/entitlements";
import { resolveErrorKey } from "@/lib/api/errors";
import type { ChangeTenantPlanResponse } from "./api";
import {
  useChangeTenantPlan,
  useConfirmPlanDowngrade,
  useGrantEntitlement,
  usePlans,
  useRetryProvisioning,
  useTenantDetail,
} from "./queries";

export function TenantDrawer({
  operatorId,
  tenantId,
  canGrant,
  canCreate,
  open,
  onOpenChange,
}: {
  operatorId: string;
  tenantId: string | null;
  canGrant: boolean;
  canCreate: boolean;
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const t = useTranslations("operator");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { push } = useToast();

  const { data: detail, isLoading } = useTenantDetail(operatorId, open ? tenantId : null);
  const { data: plans = [] } = usePlans(operatorId);

  const retryProv = useRetryProvisioning(operatorId, tenantId ?? "");
  const changePlan = useChangeTenantPlan(operatorId, tenantId ?? "");
  const confirmDowngrade = useConfirmPlanDowngrade(operatorId, tenantId ?? "");
  const grantEntitlement = useGrantEntitlement(operatorId, tenantId ?? "");

  const [targetPlan, setTargetPlan] = useState("growth");
  const [planReason, setPlanReason] = useState("");
  const [pendingPlanRes, setPendingPlanRes] = useState<ChangeTenantPlanResponse | null>(null);
  const [confirmDowngradeChecked, setConfirmDowngradeChecked] = useState(false);
  const [planError, setPlanError] = useState<string | null>(null);

  const [grantModule, setGrantModule] = useState("cost");
  const [grantSource, setGrantSource] = useState<"Plan" | "Addon" | "Trial" | "Promo" | "Manual">("Manual");
  const [grantStatus, setGrantStatus] = useState<"Active" | "Trial" | "ReadOnly" | "Suspended">("Active");
  const [grantReason, setGrantReason] = useState("");
  const [grantError, setGrantError] = useState<string | null>(null);

  const title = detail
    ? (locale === "ar" ? detail.nameAr || detail.nameEn : detail.nameEn || detail.nameAr) || detail.code
    : "";

  const handlePlanSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setPlanError(null);
    setPendingPlanRes(null);
    setConfirmDowngradeChecked(false);
    try {
      const res = await changePlan.mutateAsync({
        targetPlanCode: targetPlan,
        reason: planReason.trim(),
      });
      if (res.status === "Applied") {
        push(t("planUpdated"), "ok");
        setPlanReason("");
      } else {
        setPendingPlanRes(res);
      }
    } catch (err) {
      setPlanError(tErrors(resolveErrorKey(err)));
    }
  };

  const handleConfirmDowngrade = async () => {
    if (!pendingPlanRes?.reviewId || !confirmDowngradeChecked) return;
    setPlanError(null);
    try {
      await confirmDowngrade.mutateAsync({
        reviewId: pendingPlanRes.reviewId,
        reason: planReason.trim(),
      });
      setPendingPlanRes(null);
      setConfirmDowngradeChecked(false);
      setPlanReason("");
      push(t("planDowngradeConfirmed"), "ok");
    } catch (err) {
      setPlanError(tErrors(resolveErrorKey(err)));
    }
  };

  const handleGrantSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setGrantError(null);
    try {
      await grantEntitlement.mutateAsync({
        moduleCode: grantModule,
        source: grantSource as never,
        status: grantStatus as never,
        reason: grantReason.trim() || null,
      });
      setGrantReason("");
      push(t("entitlementGranted"), "ok");
    } catch (err) {
      setGrantError(tErrors(resolveErrorKey(err)));
    }
  };

  const entitlementColumns: DataTableColumn<ModuleEntitlementDto>[] = [
    {
      key: "module",
      header: t("colModule"),
      render: (m) => <span className="font-medium">{m.moduleCode}</span>,
    },
    {
      key: "status",
      header: t("colEffectiveStatus"),
      render: (m) => (
        <StatusChip
          tone={
            m.effectiveStatus === "Active"
              ? "ok"
              : m.effectiveStatus === "Trial"
                ? "info"
                : m.effectiveStatus === "ReadOnly" || m.effectiveStatus === "Suspended"
                  ? "danger"
                  : "neutral"
          }
        >
          {m.effectiveStatus}
        </StatusChip>
      ),
    },
    {
      key: "source",
      header: t("colSource"),
      render: (m) => m.source ?? "—",
    },
    {
      key: "endsOn",
      header: t("colEndsOn"),
      render: (m) => <span className="num">{m.endsOn ?? "—"}</span>,
    },
  ];

  return (
    <Drawer
      open={open && Boolean(tenantId)}
      onOpenChange={onOpenChange}
      title={title}
      description={detail ? `${detail.code} · ${detail.planCode} · ${detail.baseCurrency}` : undefined}
      closeLabel={tCommon("cancel")}
      size="lg"
    >
      {isLoading || !detail ? (
        <Card className="h-48 animate-pulse p-5" />
      ) : (
        <div className="space-y-6">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <StatusChip tone={detail.status === "Active" ? "ok" : "warn"}>
              {detail.status}
            </StatusChip>
            {canCreate && detail.status.toLowerCase().includes("fail") ? (
              <Button
                size="sm"
                variant="outline"
                disabled={retryProv.isPending}
                onClick={() => retryProv.mutate({})}
              >
                {t("retryProvisioning")}
              </Button>
            ) : null}
          </div>

          <div className="space-y-2">
            <h3 className="text-h2 text-foreground">{t("entitlementsTitle")}</h3>
            <DataTable
              columns={entitlementColumns}
              rows={detail.entitlements}
              getRowKey={(m) => m.moduleCode}
            />
          </div>

          {canGrant ? (
            <>
              <Card className="space-y-4 p-4">
                <h3 className="text-h2 text-foreground">{t("changePlanTitle")}</h3>
                {planError ? <InfoBanner tone="danger">{planError}</InfoBanner> : null}

                {pendingPlanRes &&
                (pendingPlanRes.status === "PendingConfirmation" ||
                  pendingPlanRes.status === "UsageVerificationUnavailable") ? (
                  <InfoBanner
                    tone="warn"
                    title={
                      pendingPlanRes.status === "UsageVerificationUnavailable"
                        ? t("usageUnavailable")
                        : t("pendingConfirmTitle")
                    }
                    action={
                      pendingPlanRes.reviewId ? (
                        <Button
                          size="sm"
                          onClick={handleConfirmDowngrade}
                          disabled={
                            !confirmDowngradeChecked || confirmDowngrade.isPending
                          }
                        >
                          {t("confirmDowngrade")}
                        </Button>
                      ) : null
                    }
                  >
                    <div className="space-y-2 text-caption">
                      {pendingPlanRes.status === "UsageVerificationUnavailable" ? (
                        <div>
                          {t("usageUnavailableDetail", {
                            currentPlan: pendingPlanRes.currentPlanCode,
                            targetPlan: pendingPlanRes.targetPlanCode,
                          })}
                        </div>
                      ) : null}
                      {pendingPlanRes.expiresAt ? (
                        <div>
                          {t("expiresAtLabel")}:{" "}
                          <span className="num">{pendingPlanRes.expiresAt}</span>
                        </div>
                      ) : null}
                      {pendingPlanRes.violations?.map((v) => (
                        <div key={v.metric} className="num">
                          {v.metric}: {v.currentUsage} / {v.targetLimit}
                        </div>
                      ))}
                      {pendingPlanRes.reviewId ? (
                        <label className="flex items-center gap-2 pt-1 font-medium text-foreground">
                          <input
                            type="checkbox"
                            checked={confirmDowngradeChecked}
                            onChange={(e) => setConfirmDowngradeChecked(e.target.checked)}
                          />
                          <span>
                            {t("confirmDowngradeAck", {
                              currentPlan: pendingPlanRes.currentPlanCode,
                              targetPlan: pendingPlanRes.targetPlanCode,
                            })}
                          </span>
                        </label>
                      ) : null}
                    </div>
                  </InfoBanner>
                ) : null}

                <form onSubmit={handlePlanSubmit} className="space-y-3">
                  <Field id="op-target-plan" label={t("targetPlanLabel")} required>
                    <Select
                      id="op-target-plan"
                      value={targetPlan}
                      onChange={(e) => setTargetPlan(e.target.value)}
                    >
                      {plans.map((p) => (
                        <option key={p.code} value={p.code}>
                          {locale === "ar" ? p.nameAr : p.nameEn} ({p.code})
                        </option>
                      ))}
                    </Select>
                  </Field>
                  <Field id="op-plan-reason" label={t("reasonLabel")} required>
                    <Textarea
                      id="op-plan-reason"
                      value={planReason}
                      onChange={(e) => setPlanReason(e.target.value)}
                      required
                    />
                  </Field>
                  <Button type="submit" disabled={changePlan.isPending}>
                    {t("submitPlanChange")}
                  </Button>
                </form>
              </Card>

              <Card className="space-y-4 p-4">
                <h3 className="text-h2 text-foreground">{t("grantTitle")}</h3>
                {grantError ? <InfoBanner tone="danger">{grantError}</InfoBanner> : null}
                <form onSubmit={handleGrantSubmit} className="space-y-3">
                  <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                    <Field id="grant-mod" label={t("moduleLabel")} required>
                      <Input
                        id="grant-mod"
                        value={grantModule}
                        onChange={(e) => setGrantModule(e.target.value)}
                        required
                      />
                    </Field>
                    <Field id="grant-source" label={t("sourceLabel")}>
                      <Select
                        id="grant-source"
                        value={grantSource}
                        onChange={(e) =>
                          setGrantSource(
                            e.target.value as "Plan" | "Addon" | "Trial" | "Promo" | "Manual",
                          )
                        }
                      >
                        <option value="Manual">Manual</option>
                        <option value="Trial">Trial</option>
                        <option value="Addon">Addon</option>
                        <option value="Promo">Promo</option>
                        <option value="Plan">Plan</option>
                      </Select>
                    </Field>
                    <Field id="grant-status" label={t("statusLabel")}>
                      <Select
                        id="grant-status"
                        value={grantStatus}
                        onChange={(e) =>
                          setGrantStatus(
                            e.target.value as "Active" | "Trial" | "ReadOnly" | "Suspended",
                          )
                        }
                      >
                        <option value="Active">Active</option>
                        <option value="Trial">Trial</option>
                        <option value="ReadOnly">ReadOnly</option>
                        <option value="Suspended">Suspended</option>
                      </Select>
                    </Field>
                  </div>
                  <Field id="grant-reason" label={t("reasonLabel")}>
                    <Input
                      id="grant-reason"
                      value={grantReason}
                      onChange={(e) => setGrantReason(e.target.value)}
                    />
                  </Field>
                  <Button type="submit" disabled={grantEntitlement.isPending}>
                    {t("grantSubmit")}
                  </Button>
                </form>
              </Card>
            </>
          ) : null}
        </div>
      )}
    </Drawer>
  );
}
