"use client";

import { useState, type FormEvent } from "react";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Button, buttonVariants } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { Link, useRouter } from "@/i18n/navigation";
import { resolveErrorKey } from "@/lib/api/errors";
import { validateTenantDraft, type TenantDraft } from "./forms";
import { useCreateTenant, useOperatorSession, usePlans } from "./queries";

const PRESETS = {
  EG: { currency: "EGP", timeZone: "Africa/Cairo", countryCode: "EG", locale: "ar" },
  SA: { currency: "SAR", timeZone: "Asia/Riyadh", countryCode: "SA", locale: "ar" },
} as const;

const INITIAL_DRAFT: TenantDraft = {
  code: "",
  nameAr: "",
  nameEn: "",
  adminEmail: "",
  adminFullNameAr: "",
  adminFullNameEn: "",
  planCode: "",
  baseCurrency: "EGP",
  timeZone: "Africa/Cairo",
  defaultLocale: "ar",
  countryCode: "EG",
};

export function NewTenantForm() {
  const t = useTranslations("operator");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const router = useRouter();

  const { data: session } = useOperatorSession();
  const { data: plans = [] } = usePlans(session?.operatorId);
  const createTenant = useCreateTenant(session?.operatorId);

  const [draft, setDraft] = useState<TenantDraft>(INITIAL_DRAFT);
  const [submitted, setSubmitted] = useState(false);
  const [serverError, setServerError] = useState<string | null>(null);

  const availablePlans = plans.filter((plan) => plan.isAvailableForNewSubscriptions);
  const errors = submitted ? validateTenantDraft(draft) : {};

  const update = <K extends keyof TenantDraft>(key: K, value: TenantDraft[K]) =>
    setDraft((current) => ({ ...current, [key]: value }));

  const applyPreset = (preset: keyof typeof PRESETS) => {
    setDraft((current) => ({ ...current, ...PRESETS[preset] }));
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setSubmitted(true);
    setServerError(null);
    if (Object.keys(validateTenantDraft(draft)).length > 0) {
      return;
    }
    try {
      const created = await createTenant.mutateAsync({
        code: draft.code.trim().toLowerCase(),
        nameAr: draft.nameAr.trim() || null,
        nameEn: draft.nameEn.trim() || null,
        planCode: draft.planCode,
        adminEmail: draft.adminEmail.trim(),
        adminFullNameAr: draft.adminFullNameAr.trim() || null,
        adminFullNameEn: draft.adminFullNameEn.trim() || null,
        baseCurrency: draft.baseCurrency,
        timeZone: draft.timeZone,
        defaultLocale: draft.defaultLocale,
        countryCode: draft.countryCode,
      });
      router.push(`/operator/tenants/${created.tenantId}?tab=provisioning`);
    } catch (error) {
      setServerError(tErrors(resolveErrorKey(error)));
    }
  };

  const fieldError = (key: keyof TenantDraft) => {
    const code = errors[key];
    if (!code) return undefined;
    if (code === "required") return t("errors.required");
    if (code === "nameRequired") return t("errors.nameRequired");
    if (key === "code") return t("errors.invalid_code");
    if (key === "adminEmail") return t("errors.invalid_adminEmail");
    return t("errors.required");
  };

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="num font-mono text-caption text-muted-foreground">
          {t("consoleTitle")} / {t("navTenants")} / {t("newTenant")}
        </div>
        <PageHeader
          title={t("newTenantTitle")}
          subtitle={t("newTenantSubtitle")}
          action={
            <Link href="/operator/tenants" className={buttonVariants({ variant: "outline" })}>
              {t("backToTenants")}
            </Link>
          }
        />
      </div>

      {availablePlans.length === 0 ? (
        <InfoBanner tone="warn">{t("noAvailablePlans")}</InfoBanner>
      ) : null}

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
        <form onSubmit={handleSubmit} className="space-y-4 lg:col-span-2" noValidate>
          {serverError ? <InfoBanner tone="danger">{serverError}</InfoBanner> : null}

          <Card className="space-y-4 p-6">
            <div className="flex items-baseline gap-3">
              <span className="num font-mono text-caption text-ink-600">01</span>
              <h2 className="text-h2 font-semibold text-foreground">{t("stepCompany")}</h2>
            </div>
            <Field id="new-code" label={t("codeLabel")} required hint={t("codeHint")} error={fieldError("code")}>
              <Input
                id="new-code"
                className="num font-mono"
                dir="ltr"
                value={draft.code}
                onChange={(event) => update("code", event.target.value)}
                autoComplete="off"
              />
            </Field>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <Field id="new-name-ar" label={t("nameArLabel")} required error={fieldError("nameAr")}>
                <Input
                  id="new-name-ar"
                  value={draft.nameAr}
                  onChange={(event) => update("nameAr", event.target.value)}
                />
              </Field>
              <Field id="new-name-en" label={t("nameEnLabel")}>
                <Input
                  id="new-name-en"
                  dir="ltr"
                  value={draft.nameEn}
                  onChange={(event) => update("nameEn", event.target.value)}
                />
              </Field>
            </div>
          </Card>

          <Card className="space-y-4 p-6">
            <div className="flex items-baseline gap-3">
              <span className="num font-mono text-caption text-ink-600">02</span>
              <h2 className="text-h2 font-semibold text-foreground">{t("stepAdmin")}</h2>
            </div>
            <Field
              id="new-admin-email"
              label={t("adminEmailLabel")}
              required
              error={fieldError("adminEmail")}
            >
              <Input
                id="new-admin-email"
                type="email"
                dir="ltr"
                className="num font-mono"
                value={draft.adminEmail}
                onChange={(event) => update("adminEmail", event.target.value)}
              />
            </Field>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <Field id="new-admin-ar" label={t("adminNameArLabel")}>
                <Input
                  id="new-admin-ar"
                  value={draft.adminFullNameAr}
                  onChange={(event) => update("adminFullNameAr", event.target.value)}
                />
              </Field>
              <Field id="new-admin-en" label={t("adminNameEnLabel")}>
                <Input
                  id="new-admin-en"
                  dir="ltr"
                  value={draft.adminFullNameEn}
                  onChange={(event) => update("adminFullNameEn", event.target.value)}
                />
              </Field>
            </div>
          </Card>

          <Card className="space-y-4 p-6">
            <div className="flex items-baseline gap-3">
              <span className="num font-mono text-caption text-ink-600">03</span>
              <h2 className="text-h2 font-semibold text-foreground">{t("stepSettings")}</h2>
            </div>
            <div className="flex flex-wrap gap-2">
              <Button size="sm" variant="outline" onClick={() => applyPreset("EG")}>
                {t("presetEgypt")}
              </Button>
              <Button size="sm" variant="outline" onClick={() => applyPreset("SA")}>
                {t("presetSaudi")}
              </Button>
            </div>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <Field id="new-plan" label={t("planLabel")} required error={fieldError("planCode")}>
                <Select
                  id="new-plan"
                  value={draft.planCode}
                  onChange={(event) => update("planCode", event.target.value)}
                >
                  <option value="" disabled>
                    {t("planLabel")}
                  </option>
                  {availablePlans.map((plan) => (
                    <option key={plan.code} value={plan.code}>
                      {locale === "ar" ? plan.nameAr : plan.nameEn} ({plan.code})
                    </option>
                  ))}
                </Select>
              </Field>
              <Field id="new-currency" label={t("currencyLabel")}>
                <Input
                  id="new-currency"
                  className="num font-mono"
                  dir="ltr"
                  value={draft.baseCurrency}
                  onChange={(event) => update("baseCurrency", event.target.value.toUpperCase())}
                />
              </Field>
              <Field id="new-timezone" label={t("timeZoneLabel")}>
                <Input
                  id="new-timezone"
                  className="num font-mono"
                  dir="ltr"
                  value={draft.timeZone}
                  onChange={(event) => update("timeZone", event.target.value)}
                />
              </Field>
              <Field id="new-locale" label={t("localeLabel")}>
                <Select
                  id="new-locale"
                  value={draft.defaultLocale}
                  onChange={(event) => update("defaultLocale", event.target.value)}
                >
                  <option value="ar">ar</option>
                  <option value="en">en</option>
                </Select>
              </Field>
              <Field id="new-country" label={t("countryLabel")}>
                <Input
                  id="new-country"
                  className="num font-mono"
                  dir="ltr"
                  value={draft.countryCode}
                  onChange={(event) => update("countryCode", event.target.value.toUpperCase())}
                />
              </Field>
            </div>
          </Card>

          <div className="flex justify-end gap-2">
            <Link href="/operator/tenants" className={buttonVariants({ variant: "outline" })}>
              {t("cancel")}
            </Link>
            <Button
              type="submit"
              disabled={createTenant.isPending || availablePlans.length === 0}
            >
              {createTenant.isPending ? t("creatingTenant") : t("createSubmit")}
            </Button>
          </div>
        </form>

        <Card className="h-fit space-y-3 p-5">
          <h2 className="text-h2 font-semibold text-foreground">{t("whatNextTitle")}</h2>
          <ol className="space-y-3 text-caption text-muted-foreground">
            <li className="flex gap-2">
              <span className="num font-mono text-ink-600">1</span>
              <span>{t("whatNextProvisioning")}</span>
            </li>
            <li className="flex gap-2">
              <span className="num font-mono text-ink-600">2</span>
              <span>{t("whatNextEntitlements")}</span>
            </li>
            <li className="flex gap-2">
              <span className="num font-mono text-ink-600">3</span>
              <span>{t("whatNextAccess")}</span>
            </li>
          </ol>
          <p className="text-caption text-muted-foreground">{t("whatNextIdempotent")}</p>
        </Card>
      </div>
    </div>
  );
}
