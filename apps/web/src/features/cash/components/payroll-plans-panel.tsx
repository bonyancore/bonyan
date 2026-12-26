"use client";

import { useState } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Drawer } from "@/components/ui/drawer";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useAuth } from "@/features/auth/auth-provider";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue } from "@/lib/format";
import {
  approvePayrollPlan,
  cancelPayrollPlan,
  createPayrollPlan,
  listPayrollPlans,
  markPayrollPlanPaid,
} from "../api";

export function PayrollPlansPanel({
  projectId,
  currency,
  canManage,
}: {
  projectId?: string;
  currency: string;
  canManage: boolean;
}) {
  const t = useTranslations("cashPayables");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;

  const [open, setOpen] = useState(false);
  const [category, setCategory] = useState("labor");
  const [label, setLabel] = useState("");
  const [payDate, setPayDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [amount, setAmount] = useState("");
  const [headcount, setHeadcount] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);

  const query = useQuery({
    queryKey: tenantQueryKey(tenantId, "cash", "payroll-plans", projectId ?? ""),
    queryFn: ({ signal }) => listPayrollPlans(projectId, signal),
    enabled: Boolean(tenantId),
  });

  const createMutation = useMutation({
    mutationFn: () =>
      createPayrollPlan({
        category,
        label: label.trim(),
        payDate,
        amount: Number(amount),
        currency: currency || "SAR",
        projectId: projectId ?? null,
        headcount: headcount ? Number(headcount) : null,
      }),
    onSuccess: () => {
      setOpen(false);
      setLabel("");
      setAmount("");
      setHeadcount("");
      setActionError(null);
      void query.refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const approveMutation = useMutation({
    mutationFn: (id: string) => approvePayrollPlan(id),
    onSuccess: () => { setActionError(null); void query.refetch(); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const paidMutation = useMutation({
    mutationFn: (id: string) => markPayrollPlanPaid(id),
    onSuccess: () => { setActionError(null); void query.refetch(); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const cancelMutation = useMutation({
    mutationFn: (id: string) => cancelPayrollPlan(id),
    onSuccess: () => { setActionError(null); void query.refetch(); },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const plans = query.data ?? [];

  return (
    <Card className="space-y-3 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Overline>{t("payrollPlansTitle")}</Overline>
        {canManage ? (
          <Button size="sm" variant="outline" onClick={() => setOpen(true)}>
            <Plus className="size-3.5" aria-hidden />
            {t("addPayrollPlan")}
          </Button>
        ) : null}
      </div>
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      {query.isLoading ? (
        <Card className="h-20 animate-pulse" />
      ) : plans.length === 0 ? (
        <p className="text-caption text-muted-foreground">{t("noPayrollPlans")}</p>
      ) : (
        <ul className="divide-y text-ui">
          {plans.map((plan) => (
            <li key={plan.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
              <div>
                <span className="font-medium text-foreground">{plan.label}</span>
                <span className="ms-2 text-caption text-muted-foreground">{plan.category}</span>
                <span className="ms-2 num text-caption text-muted-foreground">
                  {formatDateValue(plan.payDate, { locale, numerals })}
                </span>
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <span className="num text-caption font-medium">
                  {formatCurrency(plan.amount, plan.currency || currency || "SAR", { locale, numerals })}
                </span>
                <StatusChip tone={plan.status === "paid" ? "ok" : plan.status === "cancelled" ? "neutral" : "info"}>
                  {plan.status}
                </StatusChip>
                {canManage && plan.status === "draft" ? (
                  <Button size="sm" variant="outline" disabled={approveMutation.isPending} onClick={() => approveMutation.mutate(plan.id)}>
                    {t("approve")}
                  </Button>
                ) : null}
                {canManage && plan.status === "approved" ? (
                  <Button size="sm" variant="outline" disabled={paidMutation.isPending} onClick={() => paidMutation.mutate(plan.id)}>
                    {t("markPaid")}
                  </Button>
                ) : null}
                {canManage && (plan.status === "draft" || plan.status === "approved") ? (
                  <Button size="sm" variant="ghost" disabled={cancelMutation.isPending} onClick={() => cancelMutation.mutate(plan.id)}>
                    {tCommon("cancel")}
                  </Button>
                ) : null}
              </div>
            </li>
          ))}
        </ul>
      )}

      <Drawer
        open={open}
        onOpenChange={setOpen}
        title={t("addPayrollPlan")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={() => setOpen(false)}>
              {tCommon("cancel")}
            </Button>
            <Button
              disabled={createMutation.isPending || !label.trim() || !payDate || !(Number(amount) > 0)}
              onClick={() => createMutation.mutate()}
            >
              {tCommon("save")}
            </Button>
          </div>
        }
      >
        <div className="space-y-3">
          <Field id="pp-category" label={t("category")}>
            <Select id="pp-category" value={category} onChange={(e) => setCategory(e.target.value)}>
              <option value="labor">labor</option>
              <option value="staff">staff</option>
              <option value="subcontractor">subcontractor</option>
            </Select>
          </Field>
          <Field id="pp-label" label={t("label")} required>
            <Input id="pp-label" value={label} onChange={(e) => setLabel(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="pp-date" label={t("payDate")} required>
              <Input id="pp-date" type="date" value={payDate} onChange={(e) => setPayDate(e.target.value)} />
            </Field>
            <Field id="pp-amount" label={t("amount")} required>
              <Input id="pp-amount" type="number" className="num" value={amount} onChange={(e) => setAmount(e.target.value)} />
            </Field>
          </div>
          <Field id="pp-headcount" label={t("headcount")}>
            <Input id="pp-headcount" type="number" className="num" value={headcount} onChange={(e) => setHeadcount(e.target.value)} />
          </Field>
        </div>
      </Drawer>
    </Card>
  );
}
