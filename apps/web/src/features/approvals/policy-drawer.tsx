"use client";

import { useEffect, useMemo, useState } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { useLocale, useTranslations } from "next-intl";
import { useQuery } from "@tanstack/react-query";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Drawer } from "@/components/ui/drawer";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { useToast } from "@/components/ui/toast";
import { useAuthStore } from "@/features/auth/store";
import { useActiveProject } from "@/features/projects/active-project";
import { fetchRoles, type RoleSummary } from "@/features/roles/api";
import { tenantQueryKey } from "@/features/tenancy";
import { ApiError } from "@/lib/api/client";
import { resolveErrorKey } from "@/lib/api/errors";
import { useCreateApprovalPolicy } from "./mutations";
import {
  formatPolicySentence,
  formatPolicyTitle,
  getRecordTypeLabel,
  getRoleDisplayLabel,
} from "./policy-sentence";
import type { ApprovalPolicyDto } from "./types";

const RECORD_TYPES = [
  "procurement.purchase_order",
  "payment_certificate",
  "change_order",
  "site_request",
  "invoice",
  "contract",
] as const;

const FALLBACK_INTERNAL_ROLES = [
  "project_manager",
  "finance_controller",
  "owner_executive",
  "superintendent",
  "cost_qs_engineer",
  "contracts_manager",
  "procurement_officer",
] as const;

export function PolicyDrawer({
  open,
  onOpenChange,
  prefill,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  prefill?: ApprovalPolicyDto | null;
}) {
  const t = useTranslations("approvals");
  const tCommon = useTranslations("common");
  const key = open ? (prefill?.id ?? "new") : "closed";
  const [canSubmit, setCanSubmit] = useState(false);
  const [isPending, setIsPending] = useState(false);

  return (
    <Drawer
      open={open}
      onOpenChange={onOpenChange}
      title={t("drawerTitle")}
      description={t("drawerSubtitle")}
      closeLabel={tCommon("cancel")}
      footer={
        <>
          <Button variant="outline" onClick={() => onOpenChange(false)}>
            {tCommon("cancel")}
          </Button>
          <Button
            type="submit"
            form="approval-policy-form"
            disabled={!canSubmit || isPending}
          >
            {isPending ? t("creating") : t("createSubmit")}
          </Button>
        </>
      }
    >
      {open ? (
        <PolicyDrawerForm
          key={key}
          onClose={() => onOpenChange(false)}
          onValidityChange={setCanSubmit}
          onPendingChange={setIsPending}
          prefill={prefill}
        />
      ) : null}
    </Drawer>
  );
}

function PolicyDrawerForm({
  onClose,
  onValidityChange,
  onPendingChange,
  prefill,
}: {
  onClose: () => void;
  onValidityChange: (valid: boolean) => void;
  onPendingChange: (pending: boolean) => void;
  prefill?: ApprovalPolicyDto | null;
}) {
  const t = useTranslations("approvals");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { push } = useToast();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const numerals = useAuthStore((s) => s.user?.numerals ?? null);
  const { activeProject } = useActiveProject();
  const createPolicy = useCreateApprovalPolicy();

  const { data: roles = [] } = useQuery({
    queryKey: tenantQueryKey(tenantId, "roles", "for-approvals"),
    queryFn: ({ signal }) => fetchRoles(signal),
    enabled: Boolean(tenantId),
    staleTime: 5 * 60 * 1000,
  });

  const [isActive, setIsActive] = useState(true);
  const [overlapError, setOverlapError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [touched, setTouched] = useState(false);

  const tenantCurrency = prefill?.currency ?? activeProject?.contractCurrency ?? "";

  const schema = z.object({
    code: z.string().refine((value) => value.trim().length > 0, t("validation.codeRequired")),
    recordType: z.string(),
    minAmount: z
      .string()
      .refine(
        (value) => value.trim() !== "" && Number.isFinite(Number(value)) && Number(value) >= 0,
        t("validation.minNonNegative"),
      ),
    maxAmount: z.string(),
    priority: z
      .string()
      .refine((value) => {
        const parsed = value.trim() === "" ? NaN : Number(value);
        return Number.isInteger(parsed) && parsed >= 0;
      }, t("validation.priorityNonNegativeInt")),
    approverRole: z.string(),
    limitAmount: z.string(),
    effectiveFrom: z.string().min(1, t("validation.effectiveFromRequired")),
    effectiveTo: z.string(),
    isActive: z.boolean(),
  }).superRefine((data, ctx) => {
    if (data.maxAmount.trim() !== "") {
      const maxVal = Number(data.maxAmount);
      const minVal = Number(data.minAmount);
      if (!Number.isFinite(maxVal) || (Number.isFinite(minVal) && maxVal <= minVal)) {
        ctx.addIssue({ code: z.ZodIssueCode.custom, message: t("validation.maxGreaterThanMin"), path: ["maxAmount"] });
      }
    }
    if (data.limitAmount.trim() !== "") {
      const limVal = Number(data.limitAmount);
      if (!Number.isFinite(limVal) || limVal < 0) {
        ctx.addIssue({ code: z.ZodIssueCode.custom, message: t("validation.limitNonNegative"), path: ["limitAmount"] });
      }
    }
    if (data.effectiveTo.trim() && data.effectiveFrom.trim() && data.effectiveTo < data.effectiveFrom) {
      ctx.addIssue({ code: z.ZodIssueCode.custom, message: t("validation.effectiveToAfterFrom"), path: ["effectiveTo"] });
    }
  });

  const {
    register,
    handleSubmit,
    formState: { errors, isValid, dirtyFields },
    setValue,
    watch,
  } = useForm<{
    code: string;
    recordType: string;
    minAmount: string;
    maxAmount: string;
    priority: string;
    approverRole: string;
    limitAmount: string;
    effectiveFrom: string;
    effectiveTo: string;
    isActive: boolean;
  }>({
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    resolver: zodResolver(schema as any),
    mode: "onChange",
    defaultValues: {
      code: prefill ? prefill.code : "PO-STD-100K",
      recordType: prefill?.recordType ?? "procurement.purchase_order",
      minAmount: prefill ? String(prefill.minAmount) : "0",
      maxAmount: prefill && prefill.maxAmount !== null ? String(prefill.maxAmount) : "100000",
      priority: prefill ? String(prefill.priority) : "10",
      approverRole: prefill?.steps[0]?.approverSource ?? "project_manager",
      limitAmount:
        prefill?.steps[0]?.limitAmount !== null && prefill?.steps[0]?.limitAmount !== undefined
          ? String(prefill.steps[0].limitAmount)
          : "",
      effectiveFrom: prefill?.effectiveFrom ?? new Date().toISOString().slice(0, 10),
      effectiveTo: prefill?.effectiveTo ?? "",
      isActive: true,
    },
  });

  // eslint-disable-next-line react-hooks/incompatible-library
  const watchedMinAmount = watch("minAmount");
  const watchedMaxAmount = watch("maxAmount");
  const watchedRecordType = watch("recordType");
  const watchedApproverRole = watch("approverRole");

  const hasTenantCurrency = Boolean(tenantCurrency.trim());
  const showError = (field: keyof typeof dirtyFields) =>
    touched || Boolean(dirtyFields[field]);

  useEffect(() => {
    onValidityChange(hasTenantCurrency && isValid);
  }, [hasTenantCurrency, isValid, onValidityChange]);

  useEffect(() => {
    onPendingChange(createPolicy.isPending);
  }, [createPolicy.isPending, onPendingChange]);

  const internalAssignableRoles = useMemo(
    () =>
      roles.filter(
        (r) =>
          Boolean(r.code) &&
          r.audience?.toLowerCase() === "internal" &&
          r.isAssignable,
      ),
    [roles],
  );

  const roleMap = useMemo(() => {
    const map = new Map<string, RoleSummary>();
    for (const r of roles) {
      if (r.code) {
        map.set(r.code, r);
      }
    }
    return map;
  }, [roles]);


  const parsedMin = Number.isFinite(Number(watchedMinAmount)) ? Math.max(0, Number(watchedMinAmount)) : 0;
  const parsedMax =
    watchedMaxAmount.trim() && Number.isFinite(Number(watchedMaxAmount)) ? Number(watchedMaxAmount) : null;
  const previewTitle = formatPolicyTitle({
    recordType: watchedRecordType,
    minAmount: parsedMin,
    maxAmount: parsedMax,
    locale,
    numerals,
    t,
  });
  const previewSentence = formatPolicySentence(
    watchedApproverRole ? [{ order: 1, approverSource: watchedApproverRole }] : [],
    locale,
    t,
    roleMap,
  );

  const submitPolicy = async (data: {
    code: string;
    recordType: string;
    minAmount: string;
    maxAmount: string;
    priority: string;
    approverRole: string;
    limitAmount: string;
    effectiveFrom: string;
    effectiveTo: string;
    isActive: boolean;
  }) => {
    setTouched(true);
    setOverlapError(null);
    setFormError(null);

    if (!isValid) return;

    try {
      await createPolicy.mutateAsync({
        code: data.code.trim(),
        recordType: data.recordType,
        minAmount: Number(data.minAmount),
        maxAmount: data.maxAmount.trim() ? Number(data.maxAmount) : null,
        currency: tenantCurrency.trim(),
        projectId: activeProject?.id ?? null,
        trade: null,
        priority: Number(data.priority),
        effectiveFrom: data.effectiveFrom,
        effectiveTo: data.effectiveTo.trim() ? data.effectiveTo.trim() : null,
        isActive: data.isActive,
        steps: [
          {
            approverSource: data.approverRole,
            approverIds: [],
            limitAmount: data.limitAmount.trim() ? Number(data.limitAmount) : null,
          },
        ],
      });
      push(t("createdSuccess"), "ok");
      onClose();
    } catch (err) {
      if (err instanceof ApiError && err.code === "platform.approval_policy_overlap") {
        const problem = err.problem as {
          overlappingPolicyCode?: string;
          policyCode?: string;
          detail?: string;
        };
        const named = problem.overlappingPolicyCode ?? problem.policyCode;
        setOverlapError(
          named
            ? t("overlapErrorNamed", { policy: named })
            : problem.detail || tErrors(resolveErrorKey(err)),
        );
      } else {
        setFormError(tErrors(resolveErrorKey(err)));
      }
    }
  };

  return (
          <form id="approval-policy-form" onSubmit={handleSubmit(submitPolicy)} className="space-y-4" noValidate>
      {!hasTenantCurrency ? (
        <InfoBanner tone="warn">{t("missingTenantCurrency")}</InfoBanner>
      ) : null}
      {formError ? <InfoBanner tone="danger">{formError}</InfoBanner> : null}

      <Card className="bg-sand-100/70 p-4">
        <div className="text-overline font-semibold text-ink-600">{t("livePreview")}</div>
        <div className="mt-1 text-h2 text-foreground">{previewTitle}</div>
        <div className="mt-1 text-ui text-muted-foreground">{previewSentence}</div>
      </Card>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <Field
          id="policy-code"
          label={t("codeLabel")}
          error={showError("code") ? errors.code?.message : undefined}
          required
        >
          <Input
            id="policy-code"
            {...register("code")}
            required
          />
        </Field>
        <Field id="policy-record-type" label={t("recordTypeLabel")} required>
          <Select
            id="policy-record-type"
            {...register("recordType")}
          >
            {RECORD_TYPES.map((rt) => (
              <option key={rt} value={rt}>
                {getRecordTypeLabel(rt, t)}
              </option>
            ))}
          </Select>
        </Field>
      </div>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <Field
          id="policy-min"
          label={t("minAmountLabel")}
          error={overlapError ?? (showError("minAmount") ? errors.minAmount?.message : undefined)}
          required
        >
          <Input
            id="policy-min"
            type="number"
            min="0"
            className="num"
            {...register("minAmount", { onChange: () => setOverlapError(null) })}
            required
          />
        </Field>
        <Field
          id="policy-max"
          label={t("maxAmountLabel")}
          error={overlapError ?? (showError("maxAmount") ? errors.maxAmount?.message : undefined)}
        >
          <Input
            id="policy-max"
            type="number"
            min="0"
            className="num"
            {...register("maxAmount", { onChange: () => setOverlapError(null) })}
          />
        </Field>
        <Field id="policy-currency" label={t("currencyLabel")} required>
          <Input id="policy-currency" value={tenantCurrency} readOnly disabled />
        </Field>
      </div>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <Field id="policy-role" label={t("approverRoleLabel")} required>
          <Select
            id="policy-role"
            {...register("approverRole")}
          >
            {internalAssignableRoles.length > 0
              ? internalAssignableRoles.map((r) => (
                  <option key={r.id} value={r.code}>
                    {getRoleDisplayLabel(r.code, locale, t, roleMap)}
                  </option>
                ))
              : FALLBACK_INTERNAL_ROLES.map((roleCode) => (
                  <option key={roleCode} value={roleCode}>
                    {getRoleDisplayLabel(roleCode, locale, t)}
                  </option>
                ))}
          </Select>
        </Field>
        <Field
          id="policy-step-limit"
          label={t("stepLimitLabel")}
          error={showError("limitAmount") ? errors.limitAmount?.message : undefined}
        >
          <Input
            id="policy-step-limit"
            type="number"
            min="0"
            className="num"
            {...register("limitAmount")}
          />
        </Field>
      </div>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <Field
          id="policy-priority"
          label={t("priorityLabel")}
          error={showError("priority") ? errors.priority?.message : undefined}
          required
        >
          <Input
            id="policy-priority"
            type="number"
            min="0"
            step="1"
            className="num"
            {...register("priority")}
            required
          />
        </Field>
        <Field
          id="policy-from"
          label={t("effectiveFromLabel")}
          error={showError("effectiveFrom") ? errors.effectiveFrom?.message : undefined}
          required
        >
          <Input
            id="policy-from"
            type="date"
            className="num"
            {...register("effectiveFrom")}
            required
          />
        </Field>
        <Field
          id="policy-to"
          label={t("effectiveToLabel")}
          error={showError("effectiveTo") ? errors.effectiveTo?.message : undefined}
        >
          <Input
            id="policy-to"
            type="date"
            className="num"
            {...register("effectiveTo")}
          />
        </Field>
      </div>

      <Field id="policy-save-mode" label={t("saveModeLabel")}>
        <div className="flex flex-wrap gap-2" role="radiogroup" aria-label={t("saveModeLabel")}>
          <Button
            type="button"
            variant={isActive ? "primary" : "outline"}
            size="sm"
            aria-pressed={isActive}
            onClick={() => {
              setIsActive(true);
              setValue("isActive", true);
            }}
          >
            {t("saveModeActivate")}
          </Button>
          <Button
            type="button"
            variant={!isActive ? "primary" : "outline"}
            size="sm"
            aria-pressed={!isActive}
            onClick={() => {
              setIsActive(false);
              setValue("isActive", false);
            }}
          >
            {t("saveModeDraft")}
          </Button>
        </div>
      </Field>
    </form>
  );
}
