"use client";

import { useState, type FormEvent } from "react";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { resolveErrorKey } from "@/lib/api/errors";
import type { TenantDetailDto } from "../api";
import { useRetryProvisioning, useTenantDetail } from "../queries";
import { getTenantStatus, useTenantStatusMap } from "../status-maps";

export function TenantProvisioningTab({
  operatorId,
  tenantId,
  detail,
  canRetry,
}: {
  operatorId: string;
  tenantId: string;
  detail: TenantDetailDto;
  canRetry: boolean;
}) {
  const t = useTranslations("operator");
  const tErrors = useTranslations("errors");
  const { push } = useToast();
  const statusMap = useTenantStatusMap();
  const status = getTenantStatus(detail.status);
  const isProvisioning = status === "provisioning";

  const { data: live } = useTenantDetail(operatorId, tenantId);
  const retry = useRetryProvisioning(operatorId, tenantId);

  const [adminEmail, setAdminEmail] = useState("");
  const [adminNameAr, setAdminNameAr] = useState("");
  const [adminNameEn, setAdminNameEn] = useState("");
  const [error, setError] = useState<string | null>(null);

  const current = live ?? detail;

  const handleRetry = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);
    try {
      await retry.mutateAsync({
        adminEmail: adminEmail.trim() || null,
        adminFullNameAr: adminNameAr.trim() || null,
        adminFullNameEn: adminNameEn.trim() || null,
      });
      setAdminEmail("");
      setAdminNameAr("");
      setAdminNameEn("");
      push(t("provisioningRetried"), "ok");
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    }
  };

  return (
    <div className="space-y-4">
      <Card className="space-y-3 p-6">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <h2 className="text-h2 font-semibold text-foreground">{t("tabProvisioning")}</h2>
          <StatusChip tone={statusMap[status].tone}>{statusMap[status].label}</StatusChip>
        </div>
        <p className="text-caption text-muted-foreground">{t("provisioningHint")}</p>
        {isProvisioning ? (
          <InfoBanner tone="info">{t("provisioningPolling")}</InfoBanner>
        ) : null}
      </Card>

      {canRetry ? (
        <Card className="space-y-4 p-6">
          <h3 className="text-h2 font-semibold text-foreground">{t("retryProvisioning")}</h3>
          <p className="text-caption text-muted-foreground">{t("retryHint")}</p>
          {error ? <InfoBanner tone="danger">{error}</InfoBanner> : null}
          <form onSubmit={handleRetry} className="space-y-4">
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
              <Field id="retry-email" label={t("adminEmailLabel")}>
                <Input
                  id="retry-email"
                  type="email"
                  value={adminEmail}
                  onChange={(event) => setAdminEmail(event.target.value)}
                />
              </Field>
              <Field id="retry-name-ar" label={t("adminNameArLabel")}>
                <Input
                  id="retry-name-ar"
                  value={adminNameAr}
                  onChange={(event) => setAdminNameAr(event.target.value)}
                />
              </Field>
              <Field id="retry-name-en" label={t("adminNameEnLabel")}>
                <Input
                  id="retry-name-en"
                  value={adminNameEn}
                  onChange={(event) => setAdminNameEn(event.target.value)}
                />
              </Field>
            </div>
            <Button type="submit" disabled={retry.isPending}>
              {t("retrySubmit")}
            </Button>
          </form>
        </Card>
      ) : null}

      <Card className="space-y-2 p-6">
        <h3 className="text-h2 font-semibold text-foreground">{t("provisioningFacts")}</h3>
        <dl className="grid grid-cols-1 gap-3 sm:grid-cols-3">
          <div>
            <dt className="text-overline text-ink-600">{t("codeLabel")}</dt>
            <dd className="num font-mono text-ui">{current.code}</dd>
          </div>
          <div>
            <dt className="text-overline text-ink-600">{t("planLabel")}</dt>
            <dd className="num font-mono text-ui">{current.planCode}</dd>
          </div>
          <div>
            <dt className="text-overline text-ink-600">{t("entitlementsVersion")}</dt>
            <dd className="num font-mono text-ui">{current.entitlementsVersion}</dd>
          </div>
        </dl>
      </Card>
    </div>
  );
}
