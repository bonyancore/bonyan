"use client";

import * as React from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { ErrorState } from "@/components/ui/error-state";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { FormSkeleton } from "@/components/ui/skeleton";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  getCompanySettings,
  listCurrencies,
  listFiscalYears,
  listHolidays,
  listTaxCodes,
  updateCompanySettings,
  type CompanySettingsDto,
} from "./api";

export function CompanySettingsView() {
  const t = useTranslations("companySettings");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const qc = useQueryClient();
  const { user, can } = useAuth();
  const tenantId = user?.tenantId;
  const canManage = can(PERMISSIONS.CORE_COMPANY_MANAGE);

  const settingsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "core-company-settings"),
    queryFn: ({ signal }) => getCompanySettings(signal),
    enabled: Boolean(tenantId),
  });

  const currenciesQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "core-currencies"),
    queryFn: ({ signal }) => listCurrencies(signal),
    enabled: Boolean(tenantId),
  });

  const taxCodesQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "core-tax-codes"),
    queryFn: ({ signal }) => listTaxCodes(signal),
    enabled: Boolean(tenantId),
  });

  const fiscalYearsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "core-fiscal-years"),
    queryFn: ({ signal }) => listFiscalYears(signal),
    enabled: Boolean(tenantId),
  });

  const holidaysQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "core-holidays"),
    queryFn: ({ signal }) => listHolidays(signal),
    enabled: Boolean(tenantId),
  });

  const [draft, setDraft] = React.useState<CompanySettingsDto | null>(null);
  const [feedback, setFeedback] = React.useState<{ tone: "ok" | "danger"; text: string } | null>(null);

  const form: CompanySettingsDto = draft ?? settingsQuery.data ?? {};

  const saveMutation = useMutation({
    mutationFn: () =>
      updateCompanySettings({
        legalNameAr: form.legalNameAr ?? null,
        legalNameEn: form.legalNameEn ?? null,
        tradeName: form.tradeName ?? null,
        commercialRegisterNo: form.commercialRegisterNo ?? null,
        taxRegistrationNo: form.taxRegistrationNo ?? null,
        phone: form.phone ?? null,
        email: form.email ?? null,
        city: form.city ?? null,
        countryCode: form.countryCode ?? null,
      }),
    onSuccess: (updated) => {
      qc.setQueryData(tenantQueryKey(tenantId, "core-company-settings"), updated);
      setDraft(null);
      setFeedback({ tone: "ok", text: t("saved") });
    },
    onError: (err) => {
      setFeedback({ tone: "danger", text: tErrors(resolveErrorKey(err)) });
    },
  });

  const updateField = (key: keyof CompanySettingsDto, value: string) => {
    setDraft((prev) => ({ ...(prev ?? settingsQuery.data ?? {}), [key]: value }));
  };

  if (settingsQuery.isLoading) {
    return <FormSkeleton />;
  }

  if (settingsQuery.isError) {
    return (
      <ErrorState
        title={t("loadErrorTitle")}
        onRetry={() => void settingsQuery.refetch()}
      />
    );
  }

  const currencies = currenciesQuery.data ?? [];
  const taxCodes = taxCodesQuery.data ?? [];
  const fiscalYears = fiscalYearsQuery.data ?? [];
  const holidays = holidaysQuery.data ?? [];

  return (
    <div className="flex flex-col gap-5">
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      {feedback ? (
        <InfoBanner tone={feedback.tone}>{feedback.text}</InfoBanner>
      ) : null}

      <Card className="space-y-4 p-5">
        <h2 className="text-h2 font-semibold text-foreground">{t("profileTitle")}</h2>
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          <Field id="cs-name-ar" label={t("legalNameAr")}>
            <Input
              id="cs-name-ar"
              disabled={!canManage}
              value={form.legalNameAr ?? ""}
              onChange={(e) => updateField("legalNameAr", e.target.value)}
            />
          </Field>
          <Field id="cs-name-en" label={t("legalNameEn")}>
            <Input
              id="cs-name-en"
              dir="ltr"
              disabled={!canManage}
              value={form.legalNameEn ?? ""}
              onChange={(e) => updateField("legalNameEn", e.target.value)}
            />
          </Field>
          <Field id="cs-trade-name" label={t("tradeName")}>
            <Input
              id="cs-trade-name"
              disabled={!canManage}
              value={form.tradeName ?? ""}
              onChange={(e) => updateField("tradeName", e.target.value)}
            />
          </Field>
          <Field id="cs-cr" label={t("commercialRegisterNo")}>
            <Input
              id="cs-cr"
              dir="ltr"
              disabled={!canManage}
              value={form.commercialRegisterNo ?? ""}
              onChange={(e) => updateField("commercialRegisterNo", e.target.value)}
            />
          </Field>
          <Field id="cs-tax" label={t("taxRegistrationNo")}>
            <Input
              id="cs-tax"
              dir="ltr"
              disabled={!canManage}
              value={form.taxRegistrationNo ?? ""}
              onChange={(e) => updateField("taxRegistrationNo", e.target.value)}
            />
          </Field>
          <Field id="cs-phone" label={t("phone")}>
            <Input
              id="cs-phone"
              dir="ltr"
              disabled={!canManage}
              value={form.phone ?? ""}
              onChange={(e) => updateField("phone", e.target.value)}
            />
          </Field>
          <Field id="cs-email" label={t("email")}>
            <Input
              id="cs-email"
              dir="ltr"
              type="email"
              disabled={!canManage}
              value={form.email ?? ""}
              onChange={(e) => updateField("email", e.target.value)}
            />
          </Field>
          <Field id="cs-city" label={t("city")}>
            <Input
              id="cs-city"
              disabled={!canManage}
              value={form.city ?? ""}
              onChange={(e) => updateField("city", e.target.value)}
            />
          </Field>
          <Field id="cs-country" label={t("countryCode")}>
            <Input
              id="cs-country"
              dir="ltr"
              disabled={!canManage}
              value={form.countryCode ?? ""}
              onChange={(e) => updateField("countryCode", e.target.value)}
            />
          </Field>
        </div>
        {canManage ? (
          <div className="flex justify-end gap-2 border-t pt-4">
            {draft ? (
              <Button variant="outline" size="sm" onClick={() => setDraft(null)}>
                {t("cancel")}
              </Button>
            ) : null}
            <Button
              size="sm"
              disabled={saveMutation.isPending || !draft}
              onClick={() => saveMutation.mutate()}
            >
              {saveMutation.isPending ? t("saving") : t("save")}
            </Button>
          </div>
        ) : null}
      </Card>

      <div className="grid gap-4 lg:grid-cols-2">
        <Card className="space-y-3 p-5">
          <div className="flex items-center justify-between">
            <h2 className="text-h2 font-semibold text-foreground">{t("currenciesTitle")}</h2>
            <span className="num text-caption text-ink-600">{currencies.length}</span>
          </div>
          {currencies.length === 0 ? (
            <p className="text-caption text-muted-foreground">{t("empty")}</p>
          ) : (
            <ul className="divide-y text-ui">
              {currencies.map((c) => (
                <li key={c.code} className="flex items-center justify-between py-2">
                  <div>
                    <span className="num font-semibold">{c.code}</span>
                    <span className="ms-2 text-caption text-ink-700">
                      {locale === "ar" ? (c.nameAr ?? c.nameEn ?? "") : (c.nameEn ?? c.nameAr ?? "")}
                    </span>
                  </div>
                  <Chip tone={c.isActive === false ? "neutral" : "ok"}>
                    {c.isActive === false ? t("inactive") : t("active")}
                  </Chip>
                </li>
              ))}
            </ul>
          )}
        </Card>

        <Card className="space-y-3 p-5">
          <div className="flex items-center justify-between">
            <h2 className="text-h2 font-semibold text-foreground">{t("taxCodesTitle")}</h2>
            <span className="num text-caption text-ink-600">{taxCodes.length}</span>
          </div>
          {taxCodes.length === 0 ? (
            <p className="text-caption text-muted-foreground">{t("empty")}</p>
          ) : (
            <ul className="divide-y text-ui">
              {taxCodes.map((tc) => (
                <li key={tc.id} className="flex items-center justify-between py-2">
                  <div>
                    <span className="num font-semibold">{tc.code}</span>
                    <span className="ms-2 text-caption text-ink-700">
                      {locale === "ar" ? (tc.nameAr ?? tc.nameEn ?? "") : (tc.nameEn ?? tc.nameAr ?? "")}
                    </span>
                  </div>
                  {tc.currentRatePct != null ? (
                    <span className="num text-caption">{tc.currentRatePct}%</span>
                  ) : null}
                </li>
              ))}
            </ul>
          )}
        </Card>

        <Card className="space-y-3 p-5">
          <div className="flex items-center justify-between">
            <h2 className="text-h2 font-semibold text-foreground">{t("fiscalYearsTitle")}</h2>
            <span className="num text-caption text-ink-600">{fiscalYears.length}</span>
          </div>
          {fiscalYears.length === 0 ? (
            <p className="text-caption text-muted-foreground">{t("empty")}</p>
          ) : (
            <ul className="divide-y text-ui">
              {fiscalYears.map((fy) => (
                <li key={fy.id} className="flex items-center justify-between py-2">
                  <span className="font-medium">{fy.name ?? fy.code ?? fy.id.slice(0, 8)}</span>
                  <span className="num text-caption text-ink-700">
                    {[fy.startDate, fy.endDate].filter(Boolean).join(" → ") || "—"}
                  </span>
                </li>
              ))}
            </ul>
          )}
        </Card>

        <Card className="space-y-3 p-5">
          <div className="flex items-center justify-between">
            <h2 className="text-h2 font-semibold text-foreground">{t("holidaysTitle")}</h2>
            <span className="num text-caption text-ink-600">{holidays.length}</span>
          </div>
          {holidays.length === 0 ? (
            <p className="text-caption text-muted-foreground">{t("empty")}</p>
          ) : (
            <ul className="divide-y text-ui">
              {holidays.map((h) => (
                <li key={h.id} className="flex items-center justify-between py-2">
                  <span>
                    {locale === "ar" ? (h.nameAr ?? h.nameEn ?? "") : (h.nameEn ?? h.nameAr ?? "")}
                  </span>
                  <span className="num text-caption text-ink-700">{h.date ?? "—"}</span>
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>
    </div>
  );
}
