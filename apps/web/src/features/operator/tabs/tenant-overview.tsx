"use client";

import { useTranslations } from "next-intl";
import { Card } from "@/components/ui/card";
import type { TenantDetailDto } from "../api";

export function TenantOverviewTab({ detail }: { detail: TenantDetailDto }) {
  const t = useTranslations("operator");

  const items = [
    { label: t("codeLabel"), value: detail.code, mono: true },
    { label: t("planLabel"), value: detail.planCode, mono: true },
    { label: t("currencyLabel"), value: detail.baseCurrency, mono: true },
    { label: t("timeZoneLabel"), value: detail.timeZone, mono: true },
    { label: t("localeLabel"), value: detail.defaultLocale, mono: true },
    { label: t("countryLabel"), value: detail.countryCode, mono: true },
    { label: t("entitlementsVersion"), value: String(detail.entitlementsVersion), mono: true },
    { label: t("permissionsVersion"), value: String(detail.permissionsVersion), mono: true },
  ];

  return (
    <Card className="p-6">
      <h2 className="mb-4 text-h2 font-semibold text-foreground">{t("tabOverview")}</h2>
      <dl className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        {items.map((item) => (
          <div key={item.label} className="space-y-1">
            <dt className="text-overline text-ink-600">{item.label}</dt>
            <dd className={item.mono ? "num font-mono text-ui font-semibold" : "text-ui font-semibold"}>
              {item.value}
            </dd>
          </div>
        ))}
      </dl>
      <p className="mt-4 text-caption text-muted-foreground">{t("overviewReadOnly")}</p>
    </Card>
  );
}
