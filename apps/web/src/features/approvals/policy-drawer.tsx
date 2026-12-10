"use client";

import { useState, type FormEvent } from "react";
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
  "purchase_order",
  "payment_certificate",
  "change_order",
  "site_request",
  "invoice",
  "contract",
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
          <Button type="submit" form="approval-policy-form">
            {t("createSubmit")}
          </Button>
        </>
      }
    >
      {open ? (
        <PolicyDrawerForm
          key={key}
          onClose={() => onOpenChange(false)}
          prefill={prefill}
        />
      ) : null}
    </Drawer>
  );
}

function PolicyDrawerForm({
  onClose,
  prefill,
}: {
  onClose: () => void;
  prefill?: ApprovalPolicyDto | null;
}) {
  const t = useTranslations("approvals");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { push } = useToast();
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProject } = useActiveProject();
  const createPolicy = useCreateApprovalPolicy();

  const { data: roles = [] } = useQuery({
    queryKey: tenantQueryKey(tenantId, "roles", "for-approvals"),
    queryFn: ({ signal }) => fetchRoles(signal),
    enabled: Boolean(tenantId),
    staleTime: 5 * 60 * 1000,
  });

  const [code, setCode] = useState(
    prefill ? `${prefill.code}-V${prefill.version + 1}` : "PO-STD-100K",
  );
  const [recordType, setRecordType] = useState<string>(
    prefill?.recordType ?? "purchase_order",
  );
  const [minAmount, setMinAmount] = useState(
    prefill ? String(prefill.minAmount) : "0",
  );
  const [maxAmount, setMaxAmount] = useState(
    prefill && prefill.maxAmount !== null ? String(prefill.maxAmount) : "100000",
  );
  const [currency, setCurrency] = useState(
    prefill?.currency ?? activeProject?.contractCurrency ?? "SAR",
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
  const [overlapError, setOverlapError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);

  const roleMap = new Map<string, RoleSummary>();
  for (const r of roles) {
    if (r.code) {
      roleMap.set(r.code, r);
    }
  }

  const parsedMin = Number(minAmount) || 0;
  const parsedMax = maxAmount.trim() ? Number(maxAmount) : null;
  const previewTitle = formatPolicyTitle({
    recordType,
    minAmount: parsedMin,
    maxAmount: parsedMax,
    locale,
  });
  const previewSentence = formatPolicySentence(
    approverRole ? [{ order: 1, approverSource: approverRole }] : [],
    locale,
    roleMap,
  );

  const handleSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setOverlapError(null);
    setFormError(null);

    try {
      await createPolicy.mutateAsync({
        code: code.trim(),
        recordType,
        minAmount: parsedMin,
        maxAmount: parsedMax,
        currency: currency.trim() || "SAR",
        projectId: null,
        trade: null,
        priority: Number(priority) || 10,
        effectiveFrom,
        effectiveTo: effectiveTo.trim() ? effectiveTo.trim() : null,
        isActive: true,
        steps: [
          {
            approverSource: approverRole,
            approverIds: [],
            limitAmount: limitAmount.trim() ? Number(limitAmount) : null,
          },
        ],
      });
      push(t("createdSuccess"), "ok");
      onClose();
    } catch (err) {
      if (err instanceof ApiError && err.code === "platform.approval_policy_overlap") {
        setOverlapError(tErrors(resolveErrorKey(err)));
      } else {
        setFormError(tErrors(resolveErrorKey(err)));
      }
    }
  };

  return (
    <form id="approval-policy-form" onSubmit={handleSubmit} className="space-y-4">
      {formError ? <InfoBanner tone="danger">{formError}</InfoBanner> : null}

      <Card className="bg-sand-100/70 p-4">
        <div className="text-overline font-semibold text-ink-600">{t("livePreview")}</div>
        <div className="mt-1 text-h2 text-foreground">{previewTitle}</div>
        <div className="mt-1 text-ui text-muted-foreground">{previewSentence}</div>
      </Card>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <Field id="policy-code" label={t("codeLabel")} required>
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
                {getRecordTypeLabel(rt, locale)}
              </option>
            ))}
          </Select>
        </Field>
      </div>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-3">
        <Field id="policy-min" label={t("minAmountLabel")} error={overlapError ?? undefined} required>
          <Input
            id="policy-min"
            type="number"
            min="0"
            className="num"
            value={minAmount}
            onChange={(e) => setMinAmount(e.target.value)}
            required
          />
        </Field>
        <Field id="policy-max" label={t("maxAmountLabel")} error={overlapError ?? undefined}>
          <Input
            id="policy-max"
            type="number"
            min="0"
            className="num"
            value={maxAmount}
            onChange={(e) => setMaxAmount(e.target.value)}
          />
        </Field>
        <Field id="policy-currency" label={t("currencyLabel")} required>
          <Input
            id="policy-currency"
            value={currency}
            onChange={(e) => setCurrency(e.target.value)}
            required
          />
        </Field>
      </div>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
        <Field id="policy-role" label={t("approverRoleLabel")} required>
          <Select
            id="policy-role"
            value={approverRole}
            onChange={(e) => setApproverRole(e.target.value)}
          >
            {roles.length > 0 ? (
              roles
                .filter((r) => r.code)
                .map((r) => (
                  <option key={r.id} value={r.code!}>
                    {getRoleDisplayLabel(r.code!, locale, roleMap)}
                  </option>
                ))
            ) : (
              <>
                <option value="project_manager">{getRoleDisplayLabel("project_manager", locale)}</option>
                <option value="finance_controller">{getRoleDisplayLabel("finance_controller", locale)}</option>
                <option value="owner_executive">{getRoleDisplayLabel("owner_executive", locale)}</option>
              </>
            )}
          </Select>
        </Field>
        <Field id="policy-step-limit" label={t("stepLimitLabel")}>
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
        <Field id="policy-priority" label={t("priorityLabel")} required>
          <Input
            id="policy-priority"
            type="number"
            className="num"
            value={priority}
            onChange={(e) => setPriority(e.target.value)}
            required
          />
        </Field>
        <Field id="policy-from" label={t("effectiveFromLabel")} required>
          <Input
            id="policy-from"
            type="date"
            className="num"
            value={effectiveFrom}
            onChange={(e) => setEffectiveFrom(e.target.value)}
            required
          />
        </Field>
        <Field id="policy-to" label={t("effectiveToLabel")}>
          <Input
            id="policy-to"
            type="date"
            className="num"
            value={effectiveTo}
            onChange={(e) => setEffectiveTo(e.target.value)}
          />
        </Field>
      </div>
    </form>
  );
}
