"use client";

import { useEffect, useMemo, useState, type FormEvent } from "react";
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

  const tenantCurrency = prefill?.currency ?? activeProject?.contractCurrency ?? "";

  const [code, setCode] = useState(prefill ? prefill.code : "PO-STD-100K");
  const [recordType, setRecordType] = useState<string>(
    prefill?.recordType ?? "procurement.purchase_order",
  );
  const [minAmount, setMinAmount] = useState(
    prefill ? String(prefill.minAmount) : "0",
  );
  const [maxAmount, setMaxAmount] = useState(
    prefill && prefill.maxAmount !== null ? String(prefill.maxAmount) : "100000",
  );
  const [priority, setPriority] = useState(
    prefill ? String(prefill.priority) : "10",
  );
  const [approverRole, setApproverRole] = useState(
    prefill?.steps[0]?.approverSource ?? "project_manager",
  );
  const [limitAmount, setLimitAmount] = useState(
    prefill?.steps[0]?.limitAmount !== null &&
      prefill?.steps[0]?.limitAmount !== undefined
      ? String(prefill.steps[0].limitAmount)
      : "",
  );
  const [effectiveFrom, setEffectiveFrom] = useState(
    prefill?.effectiveFrom ?? new Date().toISOString().slice(0, 10),
  );
  const [effectiveTo, setEffectiveTo] = useState(prefill?.effectiveTo ?? "");
  const [isActive, setIsActive] = useState(true);
  const [overlapError, setOverlapError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [touched, setTouched] = useState(false);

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

  const validationErrors = useMemo(() => {
    const errs: Record<string, string> = {};
    if (!code.trim()) {
      errs.code = t("validation.codeRequired");
    }
    const minVal = minAmount.trim() === "" ? NaN : Number(minAmount);
    if (!Number.isFinite(minVal) || minVal < 0) {
      errs.minAmount = t("validation.minNonNegative");
    }
    if (maxAmount.trim() !== "") {
      const maxVal = Number(maxAmount);
      if (!Number.isFinite(maxVal) || (Number.isFinite(minVal) && maxVal <= minVal)) {
        errs.maxAmount = t("validation.maxGreaterThanMin");
      }
    }
    const prioVal = priority.trim() === "" ? NaN : Number(priority);
    if (!Number.isInteger(prioVal) || prioVal < 0) {
      errs.priority = t("validation.priorityNonNegativeInt");
    }
    if (limitAmount.trim() !== "") {
      const limVal = Number(limitAmount);
      if (!Number.isFinite(limVal) || limVal < 0) {
        errs.limitAmount = t("validation.limitNonNegative");
      }
    }
    if (!effectiveFrom.trim()) {
      errs.effectiveFrom = t("validation.effectiveFromRequired");
    }
    if (effectiveTo.trim() && effectiveFrom.trim() && effectiveTo < effectiveFrom) {
      errs.effectiveTo = t("validation.effectiveToAfterFrom");
    }
    return errs;
  }, [code, minAmount, maxAmount, priority, limitAmount, effectiveFrom, effectiveTo, t]);

  const hasTenantCurrency = Boolean(tenantCurrency.trim());
  const isValid = hasTenantCurrency && Object.keys(validationErrors).length === 0;

  useEffect(() => {
    onValidityChange(isValid);
  }, [isValid, onValidityChange]);

  useEffect(() => {
    onPendingChange(createPolicy.isPending);
  }, [createPolicy.isPending, onPendingChange]);

  const parsedMin = Number.isFinite(Number(minAmount)) ? Math.max(0, Number(minAmount)) : 0;
  const parsedMax =
    maxAmount.trim() && Number.isFinite(Number(maxAmount)) ? Number(maxAmount) : null;
  const previewTitle = formatPolicyTitle({
    recordType,
    minAmount: parsedMin,
    maxAmount: parsedMax,
    locale,
    numerals,
    t,
  });
  const previewSentence = formatPolicySentence(
    approverRole ? [{ order: 1, approverSource: approverRole }] : [],
    locale,
    t,
    roleMap,
  );

  const handleSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setTouched(true);
    setOverlapError(null);
    setFormError(null);

    if (!isValid) {
      return;
    }

    try {
      await createPolicy.mutateAsync({
        code: code.trim(),
        recordType,
        minAmount: Number(minAmount),
        maxAmount: maxAmount.trim() ? Number(maxAmount) : null,
        currency: tenantCurrency.trim(),
        projectId: activeProject?.id ?? null,
        trade: null,
        priority: Number(priority),
        effectiveFrom,
        effectiveTo: effectiveTo.trim() ? effectiveTo.trim() : null,
        isActive,
        steps: [
          {
            approverSource: approverRole,
            approverIds: [],
            limitAmount: limitAmount.trim() ? Number(limitAmount) : null,
            ruleMode: "any",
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
    <form id="approval-policy-form" onSubmit={handleSubmit} className="space-y-4" noValidate>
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
          error={touched ? validationErrors.code : undefined}
          required
        >
          <Input
            id="policy-code"
            value={code}
            onChange={(e) => setCode(e.target.value)}
            required
          />
        </Field>
        <Field id="policy-record-type" label={t("recordTypeLabel")} required>
          <Select
            id="policy-record-type"
            value={recordType}
            onChange={(e) => setRecordType(e.target.value)}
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
          error={overlapError ?? (touched ? validationErrors.minAmount : undefined)}
          required
        >
          <Input
            id="policy-min"
            type="number"
            min="0"
            className="num"
            value={minAmount}
            onChange={(e) => {
              setOverlapError(null);
              setMinAmount(e.target.value);
            }}
            required
          />
        </Field>
        <Field
          id="policy-max"
          label={t("maxAmountLabel")}
          error={overlapError ?? (touched ? validationErrors.maxAmount : undefined)}
        >
          <Input
            id="policy-max"
            type="number"
            min="0"
            className="num"
            value={maxAmount}
            onChange={(e) => {
              setOverlapError(null);
              setMaxAmount(e.target.value);
            }}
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
            value={approverRole}
            onChange={(e) => setApproverRole(e.target.value)}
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
          error={touched ? validationErrors.limitAmount : undefined}
        >
          <Input
            id="policy-step-limit"
            type="number"
            min="0"
            className="num"
            value={limitAmount}
            onChange={(e) => setLimitAmount(e.target.value)}
          />
        </Field>
      </div>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <Field
          id="policy-priority"
          label={t("priorityLabel")}
          error={touched ? validationErrors.priority : undefined}
          required
        >
          <Input
            id="policy-priority"
            type="number"
            min="0"
            step="1"
            className="num"
            value={priority}
            onChange={(e) => setPriority(e.target.value)}
            required
          />
        </Field>
        <Field
          id="policy-from"
          label={t("effectiveFromLabel")}
          error={touched ? validationErrors.effectiveFrom : undefined}
          required
        >
          <Input
            id="policy-from"
            type="date"
            className="num"
            value={effectiveFrom}
            onChange={(e) => setEffectiveFrom(e.target.value)}
            required
          />
        </Field>
        <Field
          id="policy-to"
          label={t("effectiveToLabel")}
          error={touched ? validationErrors.effectiveTo : undefined}
        >
          <Input
            id="policy-to"
            type="date"
            className="num"
            value={effectiveTo}
            onChange={(e) => setEffectiveTo(e.target.value)}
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
            onClick={() => setIsActive(true)}
          >
            {t("saveModeActivate")}
          </Button>
          <Button
            type="button"
            variant={!isActive ? "primary" : "outline"}
            size="sm"
            aria-pressed={!isActive}
            onClick={() => setIsActive(false)}
          >
            {t("saveModeDraft")}
          </Button>
        </div>
      </Field>
    </form>
  );
}
