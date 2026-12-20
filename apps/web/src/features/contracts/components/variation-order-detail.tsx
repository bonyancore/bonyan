"use client";

import { useLocale, useTranslations } from "next-intl";
import { AlertTriangle } from "lucide-react";
import { Card } from "@/components/ui/card";
import { InfoBanner } from "@/components/ui/info-banner";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { useCan } from "@/features/authorization/hooks/use-can";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { useVariation } from "../queries";

export function VariationOrderDetail({ id }: { id: string }) {
  const t = useTranslations("contracts");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const canView = useCan(PERMISSIONS.CONTRACTS_VARIATION_VIEW);
  const query = useVariation(id);

  if (!canView) {
    return (
      <>
        <PageHeader title={t("variationDetailTitle")} subtitle={t("variationDetailSubtitle")} />
        <InfoBanner tone="danger">{t("variationPermissionDenied")}</InfoBanner>
      </>
    );
  }

  if (query.isLoading) {
    return <Card className="h-40 animate-pulse" />;
  }
  if (query.isError || !query.data) {
    return (
      <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
        <div className="flex items-center gap-2 text-ui text-danger-900">
          <AlertTriangle className="h-4 w-4" />
          <span role="alert">{tErrors(resolveErrorKey(query.error))}</span>
        </div>
      </Card>
    );
  }

  const v = query.data;
  return (
    <>
      <PageHeader
        title={v.variationNumber}
        subtitle={v.title}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: t("title"), href: "/contracts" },
          { label: v.contractId, href: `/contracts/${v.contractId}` },
          { label: t("variationsTitle"), href: `/contracts/${v.contractId}/variations` },
          { label: v.variationNumber },
        ]}
      />
      <Card className="grid gap-4 p-4 text-ui sm:grid-cols-2 lg:grid-cols-3">
        <div>
          <span className="block text-caption text-muted-foreground">{t("status")}</span>
          <span>{v.status}</span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("variationType")}</span>
          <span>{v.variationType}</span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("estimatedAmount")}</span>
          <span className="num">
            {v.estimatedAmount != null ? formatCurrency(v.estimatedAmount, v.currency, { locale, numerals }) : "—"}
          </span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("approvedAmount")}</span>
          <span className="num">
            {v.approvedAmount != null ? formatCurrency(v.approvedAmount, v.currency, { locale, numerals }) : "—"}
          </span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("timeImpactDays")}</span>
          <span className="num">{v.timeImpactDays ?? "—"}</span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("referenceDoc")}</span>
          <span>{v.referenceDoc ?? "—"}</span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("submittedAt")}</span>
          <span className="num">
            {v.submittedAt ? formatDateValue(v.submittedAt, { locale, numerals, dateStyle: "short" }) : "—"}
          </span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("decidedAt")}</span>
          <span className="num">
            {v.decidedAt ? formatDateValue(v.decidedAt, { locale, numerals, dateStyle: "short" }) : "—"}
          </span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("decisionReason")}</span>
          <span>{v.decisionReason ?? "—"}</span>
        </div>
        {v.description ? (
          <div className="sm:col-span-2 lg:col-span-3">
            <span className="block text-caption text-muted-foreground">{t("description")}</span>
            <span>{v.description}</span>
          </div>
        ) : null}
      </Card>
    </>
  );
}
