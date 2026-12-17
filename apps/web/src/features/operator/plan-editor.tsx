"use client";

import { useEffect, useMemo, useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Button, buttonVariants } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Checkbox, Field, Input, Switch } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { Link, useRouter } from "@/i18n/navigation";
import { resolveErrorKey } from "@/lib/api/errors";
import type { PlanDto } from "./api";
import {
  buildPlanModules,
  type PlanModuleSelection,
} from "./forms";
import { OPERATOR_PERMISSIONS, canOperate } from "./permissions";
import { useCatalog, useCreatePlan, useOperatorSession, useUpdatePlan } from "./queries";

type ModuleSelection = Record<string, PlanModuleSelection>;

export function PlanEditor({ plan }: { plan: PlanDto | null }) {
  const t = useTranslations("operator");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const router = useRouter();

  const { data: session } = useOperatorSession();
  const operatorId = session?.operatorId;
  const canManage = canOperate(session, OPERATOR_PERMISSIONS.catalogManage);
  const { data: catalog } = useCatalog(operatorId);
  const createPlan = useCreatePlan(operatorId);
  const updatePlan = useUpdatePlan(operatorId);

  const isEdit = Boolean(plan);

  const moduleOptions = useMemo(() => {
    const fromCatalog = (catalog?.modules ?? []).map((mod) => ({
      code: mod.code,
      nameAr: mod.nameAr,
      nameEn: mod.nameEn,
    }));
    if (fromCatalog.length > 0) return fromCatalog;
    return (plan?.modules ?? []).map((mod) => ({
      code: mod.moduleCode,
      nameAr: mod.moduleCode,
      nameEn: mod.moduleCode,
    }));
  }, [catalog, plan]);

  const planDefaults = useMemo<ModuleSelection>(() => {
    const map: ModuleSelection = {};
    for (const mod of plan?.modules ?? []) {
      map[mod.moduleCode] = {
        moduleCode: mod.moduleCode,
        included: mod.included,
      };
    }
    return map;
  }, [plan]);

  const [available, setAvailable] = useState(plan?.isAvailableForNewSubscriptions ?? true);
  const [selections, setSelections] = useState<ModuleSelection>(planDefaults);
  const [serverError, setServerError] = useState<string | null>(null);
  const [dirty, setDirty] = useState(false);

  const schema = z.object({
    code: z.string(),
    nameAr: z.string().refine((value) => value.trim().length > 0, t("errors.required")),
    nameEn: z.string().optional(),
    tierRank: z.string().refine((value) => {
      const trimmed = value.trim();
      return trimmed !== "" && Number.isInteger(Number(trimmed)) && Number(trimmed) >= 0;
    }, t("errors.invalid_tier")),
  }).superRefine((data, ctx) => {
    if (!isEdit && !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(data.code.trim())) {
      ctx.addIssue({ code: z.ZodIssueCode.custom, message: t("errors.invalid_code"), path: ["code"] });
    }
  });

  const {
    register,
    handleSubmit,
    formState: { errors },
    watch,
  } = useForm<{ code: string; nameAr: string; nameEn?: string; tierRank: string }>({
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(schema as any),
    defaultValues: {
      code: plan?.code ?? "",
      nameAr: plan?.nameAr ?? "",
      nameEn: plan?.nameEn ?? "",
      tierRank: String(plan?.tierRank ?? 1),
    },
  });

  // eslint-disable-next-line react-hooks/incompatible-library
  const codeValue = watch("code");
  const codeInvalid = !isEdit && !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test((codeValue ?? "").trim());

  useEffect(() => {
    if (!dirty) return;
    const handler = (event: BeforeUnloadEvent) => {
      event.preventDefault();
    };
    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, [dirty]);

  const rows = moduleOptions.map((option) => {
    const selection =
      selections[option.code] ??
      planDefaults[option.code] ?? {
        moduleCode: option.code,
        included: false,
      };
    return { ...option, ...selection, moduleCode: option.code };
  });


  const updateModule = (moduleCode: string, patch: Partial<PlanModuleSelection>) => {
    setDirty(true);
    setSelections((current) => {
      const base =
        current[moduleCode] ??
        planDefaults[moduleCode] ?? { moduleCode, included: false };
      return { ...current, [moduleCode]: { ...base, ...patch } };
    });
  };

  const submitPlan = async (data: { code: string; nameAr: string; nameEn?: string; tierRank: string }) => {
    setServerError(null);
    if (codeInvalid) return;
    const payload = {
      nameAr: data.nameAr.trim(),
      nameEn: (data.nameEn ?? "").trim() || data.nameAr.trim(),
      tierRank: Number(data.tierRank),
      isAvailableForNewSubscriptions: available,
      modules: buildPlanModules(rows),
    };

    try {
      if (plan) {
        await updatePlan.mutateAsync({ code: plan.code, body: payload });
      } else {
        await createPlan.mutateAsync({ code: data.code.trim().toLowerCase(), ...payload });
      }
      setDirty(false);
      router.push("/operator/plans");
    } catch (error) {
      setServerError(tErrors(resolveErrorKey(error)));
    }
  };

  if (!canManage) {
    return (
      <div className="space-y-4">
        <InfoBanner tone="danger" title={t("forbiddenTitle")}>
          {t("catalogManageRequired")}
        </InfoBanner>
        <Link href="/operator/plans" className={buttonVariants({ variant: "outline" })}>
          {t("backToPlans")}
        </Link>
      </div>
    );
  }

  const pending = createPlan.isPending || updatePlan.isPending;

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="num font-mono text-caption text-muted-foreground">
          {t("consoleTitle")} / {t("navPlans")} / {isEdit ? plan?.code : t("newPlan")}
        </div>
        <PageHeader
          title={isEdit ? t("editPlanTitle") : t("newPlanTitle")}
          subtitle={isEdit ? t("editPlanSubtitle") : t("newPlanSubtitle")}
          action={
            <Link href="/operator/plans" className={buttonVariants({ variant: "outline" })}>
              {t("backToPlans")}
            </Link>
          }
        />
      </div>

      {serverError ? <InfoBanner tone="danger">{serverError}</InfoBanner> : null}

      <form onSubmit={handleSubmit(submitPlan)} className="space-y-4" noValidate>
        <Card className="space-y-4 p-6">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <Field
              id="plan-code"
              label={t("codeLabel")}
              required
              hint={isEdit ? t("planCodeImmutable") : t("codeHint")}
              error={errors.code?.message}
            >
              <Input
                id="plan-code"
                className="num font-mono"
                dir="ltr"
                {...register("code", { onChange: () => setDirty(true) })}
                disabled={isEdit}
                required
              />
            </Field>
            <Field
              id="plan-tier"
              label={t("tierRankLabel")}
              required
              error={errors.tierRank?.message}
            >
              <Input
                id="plan-tier"
                type="number"
                min={0}
                className="num"
                {...register("tierRank", { onChange: () => setDirty(true) })}
              />
            </Field>
            <Field
              id="plan-name-ar"
              label={t("nameArLabel")}
              required
              error={errors.nameAr?.message}
            >
              <Input
                id="plan-name-ar"
                {...register("nameAr", { onChange: () => setDirty(true) })}
              />
            </Field>
            <Field id="plan-name-en" label={t("nameEnLabel")}>
              <Input
                id="plan-name-en"
                dir="ltr"
                {...register("nameEn", { onChange: () => setDirty(true) })}
              />
            </Field>
          </div>
          <div className="flex items-center justify-between gap-4">
            <span className="text-caption text-muted-foreground">{t("availableLabel")}</span>
            <Switch
              checked={available}
              onCheckedChange={(checked) => {
                setDirty(true);
                setAvailable(checked);
              }}
              label={t("availableLabel")}
            />
          </div>
        </Card>

        <Card className="space-y-3 p-6">
          <div>
            <h2 className="text-h2 font-semibold text-foreground">{t("moduleMatrixTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("moduleMatrixHint")}</p>
          </div>
          <div className="space-y-2">
            {rows.map((row) => (
              <div
                key={row.moduleCode}
                className="flex items-center gap-3 rounded-md border border-border p-3"
              >
                <Checkbox
                  id={`plan-module-${row.moduleCode}`}
                  checked={row.included}
                  onCheckedChange={(checked) =>
                    updateModule(row.moduleCode, { included: checked })
                  }
                />
                <label htmlFor={`plan-module-${row.moduleCode}`} className="text-ui">
                  {locale === "ar" ? row.nameAr : row.nameEn}
                  <span className="num ms-2 font-mono text-caption text-muted-foreground">
                    {row.moduleCode}
                  </span>
                </label>
              </div>
            ))}
          </div>
        </Card>

        <div className="flex justify-end gap-2">
          <Link href="/operator/plans" className={buttonVariants({ variant: "outline" })}>
            {t("cancel")}
          </Link>
          <Button type="submit" disabled={pending || codeInvalid}>
            {pending ? t("savingPlan") : t("savePlan")}
          </Button>
        </div>
      </form>
    </div>
  );
}
