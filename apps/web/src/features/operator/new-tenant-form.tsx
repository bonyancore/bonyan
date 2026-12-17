"use client";

import { useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Button, buttonVariants } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { Link, useRouter } from "@/i18n/navigation";
import { resolveErrorKey } from "@/lib/api/errors";
import type { TenantDraft } from "./forms";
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

  const [serverError, setServerError] = useState<string | null>(null);

  const availablePlans = plans.filter((plan) => plan.isAvailableForNewSubscriptions);

  const codePattern = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;
  const emailPattern = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

  const schema = z.object({
    code: z
      .string()
      .min(1, t("errors.required"))
      .refine((value) => codePattern.test(value.trim()), t("errors.invalid_code")),
    nameAr: z.string(),
    nameEn: z.string().optional(),
    adminEmail: z
      .string()
      .min(1, t("errors.required"))
      .refine((value) => emailPattern.test(value.trim()), t("errors.invalid_adminEmail")),
    adminFullNameAr: z.string().optional(),
    adminFullNameEn: z.string().optional(),
    planCode: z.string().min(1, t("errors.required")),
    baseCurrency: z.string(),
    timeZone: z.string(),
    defaultLocale: z.string(),
    countryCode: z.string(),
  }).superRefine((data, ctx) => {
    if (!data.nameAr.trim() && !(data.nameEn ?? "").trim()) {
      ctx.addIssue({ code: z.ZodIssueCode.custom, message: t("errors.nameRequired"), path: ["nameAr"] });
    }
  });

  const {
    register,
    handleSubmit,
    formState: { errors },
    setValue,
  } = useForm<TenantDraft>({
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(schema as any),
    defaultValues: INITIAL_DRAFT,
  });

  const update = <K extends keyof TenantDraft>(key: K, value: TenantDraft[K]) =>
    setValue(key, value as never);

  const applyPreset = (preset: keyof typeof PRESETS) => {
    const presetValues = PRESETS[preset];
    (Object.keys(presetValues) as Array<keyof typeof presetValues>).forEach((key) => {
      setValue(key as keyof TenantDraft, presetValues[key]);
    });
  };

  const submitTenant = async (data: TenantDraft) => {
    setServerError(null);
    try {
      const created = await createTenant.mutateAsync({
        code: data.code.trim().toLowerCase(),
        nameAr: data.nameAr.trim() || null,
        nameEn: (data.nameEn ?? "").trim() || null,
        planCode: data.planCode,
        adminEmail: data.adminEmail.trim(),
        adminFullNameAr: data.adminFullNameAr.trim() || null,
        adminFullNameEn: data.adminFullNameEn.trim() || null,
        baseCurrency: data.baseCurrency,
        timeZone: data.timeZone,
        defaultLocale: data.defaultLocale,
        countryCode: data.countryCode,
      });
      router.push(`/operator/tenants/${created.tenantId}?tab=provisioning`);
    } catch (error) {
      setServerError(tErrors(resolveErrorKey(error)));
    }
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
        <form onSubmit={handleSubmit(submitTenant)} className="space-y-4 lg:col-span-2" noValidate>
          {serverError ? <InfoBanner tone="danger">{serverError}</InfoBanner> : null}

          <Card className="space-y-4 p-6">
            <div className="flex items-baseline gap-3">
              <span className="num font-mono text-caption text-ink-600">01</span>
              <h2 className="text-h2 font-semibold text-foreground">{t("stepCompany")}</h2>
            </div>
            <Field id="new-code" label={t("codeLabel")} required hint={t("codeHint")} error={errors.code?.message}>
              <Input
                id="new-code"
                className="num font-mono"
                dir="ltr"
                {...register("code", { onChange: (event) => update("code", event.target.value) })}
                autoComplete="off"
              />
            </Field>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <Field id="new-name-ar" label={t("nameArLabel")} required error={errors.nameAr?.message}>
                <Input
                  id="new-name-ar"
                  {...register("nameAr", { onChange: (event) => update("nameAr", event.target.value) })}
                />
              </Field>
              <Field id="new-name-en" label={t("nameEnLabel")}>
                <Input
                  id="new-name-en"
                  dir="ltr"
                  {...register("nameEn", { onChange: (event) => update("nameEn", event.target.value) })}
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
              error={errors.adminEmail?.message}
            >
              <Input
                id="new-admin-email"
                type="email"
                dir="ltr"
                className="num font-mono"
                {...register("adminEmail", { onChange: (event) => update("adminEmail", event.target.value) })}
              />
            </Field>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <Field id="new-admin-ar" label={t("adminNameArLabel")}>
                <Input
                  id="new-admin-ar"
                  {...register("adminFullNameAr", { onChange: (event) => update("adminFullNameAr", event.target.value) })}
                />
              </Field>
              <Field id="new-admin-en" label={t("adminNameEnLabel")}>
                <Input
                  id="new-admin-en"
                  dir="ltr"
                  {...register("adminFullNameEn", { onChange: (event) => update("adminFullNameEn", event.target.value) })}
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
              <Field id="new-plan" label={t("planLabel")} required error={errors.planCode?.message}>
                <Select
                  id="new-plan"
                  {...register("planCode", { onChange: (event) => update("planCode", event.target.value) })}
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
                  {...register("baseCurrency", { onChange: (event) => update("baseCurrency", event.target.value.toUpperCase()) })}
                />
              </Field>
              <Field id="new-timezone" label={t("timeZoneLabel")}>
                <Input
                  id="new-timezone"
                  className="num font-mono"
                  dir="ltr"
                  {...register("timeZone", { onChange: (event) => update("timeZone", event.target.value) })}
                />
              </Field>
              <Field id="new-locale" label={t("localeLabel")}>
                <Select
                  id="new-locale"
                  {...register("defaultLocale", { onChange: (event) => update("defaultLocale", event.target.value) })}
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
                  {...register("countryCode", { onChange: (event) => update("countryCode", event.target.value.toUpperCase()) })}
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
