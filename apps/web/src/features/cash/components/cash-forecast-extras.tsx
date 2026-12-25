"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { useAuth } from "@/features/auth/auth-provider";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue } from "@/lib/format";
import {
  cancelCommitment,
  cancelPlannedItem,
  createCommitment,
  createPlannedItem,
  listCommitments,
  listPlannedItems,
  realizePlannedItem,
  settleCommitment,
} from "../api";

interface CashForecastExtrasProps {
  projectId: string;
  currency: string;
  canPlan: boolean;
}

export function CashForecastExtras({ projectId, currency, canPlan }: CashForecastExtrasProps) {
  const t = useTranslations("cashForecast");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const tenantId = user?.tenantId;
  const qc = useQueryClient();
  const { push } = useToast();

  const today = new Date().toISOString().slice(0, 10);

  const [commitOpen, setCommitOpen] = useState(false);
  const [commitCounterparty, setCommitCounterparty] = useState("");
  const [commitRef, setCommitRef] = useState("");
  const [commitAmount, setCommitAmount] = useState("");
  const [commitDate, setCommitDate] = useState(today);
  const [commitError, setCommitError] = useState<string | null>(null);

  const [planOpen, setPlanOpen] = useState(false);
  const [planDirection, setPlanDirection] = useState("outflow");
  const [planCategory, setPlanCategory] = useState("operating");
  const [planLabel, setPlanLabel] = useState("");
  const [planAmount, setPlanAmount] = useState("");
  const [planDate, setPlanDate] = useState(today);
  const [planConfidence, setPlanConfidence] = useState("expected");
  const [planError, setPlanError] = useState<string | null>(null);

  const commitmentsKey = tenantQueryKey(tenantId, "cash-commitments", projectId);
  const plannedKey = tenantQueryKey(tenantId, "cash-planned-items", projectId);

  const commitmentsQuery = useQuery({
    queryKey: commitmentsKey,
    queryFn: ({ signal }) => listCommitments(projectId, signal),
    enabled: Boolean(tenantId && projectId),
  });

  const plannedQuery = useQuery({
    queryKey: plannedKey,
    queryFn: ({ signal }) => listPlannedItems(projectId, signal),
    enabled: Boolean(tenantId && projectId),
  });

  const createCommitMutation = useMutation({
    mutationFn: () =>
      createCommitment({
        projectId,
        counterpartyName: commitCounterparty.trim(),
        referenceNumber: commitRef.trim() || null,
        amount: Number(commitAmount) || 0,
        currency: currency || "SAR",
        expectedDate: commitDate,
      }),
    onSuccess: () => {
      setCommitOpen(false);
      setCommitCounterparty("");
      setCommitRef("");
      setCommitAmount("");
      setCommitError(null);
      push(t("commitmentCreatedOk"), "ok");
      void qc.invalidateQueries({ queryKey: commitmentsKey });
    },
    onError: (err) => setCommitError(tErrors(resolveErrorKey(err))),
  });

  const settleCommitMutation = useMutation({
    mutationFn: ({ id, amount }: { id: string; amount: number }) => settleCommitment(id, amount),
    onSuccess: () => {
      push(t("commitmentSettledOk"), "ok");
      void qc.invalidateQueries({ queryKey: commitmentsKey });
    },
  });

  const cancelCommitMutation = useMutation({
    mutationFn: (id: string) => cancelCommitment(id),
    onSuccess: () => {
      push(t("commitmentCancelledOk"), "ok");
      void qc.invalidateQueries({ queryKey: commitmentsKey });
    },
  });

  const createPlanMutation = useMutation({
    mutationFn: () =>
      createPlannedItem({
        projectId,
        direction: planDirection,
        category: planCategory.trim() || "operating",
        label: planLabel.trim(),
        expectedDate: planDate,
        amount: Number(planAmount) || 0,
        currency: currency || "SAR",
        confidence: planConfidence,
      }),
    onSuccess: () => {
      setPlanOpen(false);
      setPlanLabel("");
      setPlanAmount("");
      setPlanError(null);
      push(t("plannedItemCreatedOk"), "ok");
      void qc.invalidateQueries({ queryKey: plannedKey });
    },
    onError: (err) => setPlanError(tErrors(resolveErrorKey(err))),
  });

  const realizePlanMutation = useMutation({
    mutationFn: (id: string) => realizePlannedItem(id),
    onSuccess: () => {
      push(t("plannedItemRealizedOk"), "ok");
      void qc.invalidateQueries({ queryKey: plannedKey });
    },
  });

  const cancelPlanMutation = useMutation({
    mutationFn: (id: string) => cancelPlannedItem(id),
    onSuccess: () => {
      push(t("plannedItemCancelledOk"), "ok");
      void qc.invalidateQueries({ queryKey: plannedKey });
    },
  });

  const commitments = commitmentsQuery.data ?? [];
  const plannedItems = plannedQuery.data ?? [];

  return (
    <div className="grid gap-4 lg:grid-cols-2">
      <Card className="space-y-3 p-4">
        <div className="flex items-center justify-between gap-2">
          <Overline>{t("commitmentsTitle")}</Overline>
          {canPlan ? (
            <Button
              size="sm"
              variant="outline"
              onClick={() => {
                setCommitError(null);
                setCommitOpen(true);
              }}
            >
              <Plus className="size-3.5" aria-hidden />
              {t("addCommitment")}
            </Button>
          ) : null}
        </div>

        {commitmentsQuery.isLoading ? (
          <Card className="h-20 animate-pulse" />
        ) : commitments.length === 0 ? (
          <p className="text-caption text-muted-foreground">{t("noCommitments")}</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th className="py-2 pe-2 text-start font-medium">{t("counterparty")}</th>
                  <th className="py-2 pe-2 text-start font-medium">{t("expectedDate")}</th>
                  <th className="py-2 pe-2 text-start font-medium">{t("amount")}</th>
                  <th className="py-2 pe-2 text-start font-medium">{t("status")}</th>
                  {canPlan ? <th className="py-2 text-end font-medium">{t("actions")}</th> : null}
                </tr>
              </thead>
              <tbody>
                {commitments.map((c) => (
                  <tr key={c.id} className="border-b border-border/60 last:border-0">
                    <td className="py-2 pe-2">
                      <div className="font-medium text-foreground">{c.counterpartyName}</div>
                      {c.referenceNumber ? (
                        <div className="num text-caption text-muted-foreground">{c.referenceNumber}</div>
                      ) : null}
                    </td>
                    <td className="num py-2 pe-2 text-caption text-muted-foreground">
                      {formatDateValue(c.expectedDate, { locale, numerals })}
                    </td>
                    <td className="num py-2 pe-2">
                      {formatCurrency(c.amount, c.currency || currency, { locale, numerals })}
                    </td>
                    <td className="py-2 pe-2">
                      <StatusChip
                        tone={c.status === "settled" ? "ok" : c.status === "cancelled" ? "neutral" : "info"}
                      >
                        {c.status}
                      </StatusChip>
                    </td>
                    {canPlan ? (
                      <td className="py-2 text-end">
                        {c.status === "open" || c.status === "active" || c.status === "pending" ? (
                          <div className="inline-flex gap-1">
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={settleCommitMutation.isPending}
                              onClick={() => settleCommitMutation.mutate({ id: c.id, amount: c.amount })}
                            >
                              {t("settle")}
                            </Button>
                            <Button
                              size="sm"
                              variant="ghost"
                              disabled={cancelCommitMutation.isPending}
                              onClick={() => cancelCommitMutation.mutate(c.id)}
                            >
                              {tCommon("cancel")}
                            </Button>
                          </div>
                        ) : null}
                      </td>
                    ) : null}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      <Card className="space-y-3 p-4">
        <div className="flex items-center justify-between gap-2">
          <Overline>{t("plannedItemsTitle")}</Overline>
          {canPlan ? (
            <Button
              size="sm"
              variant="outline"
              onClick={() => {
                setPlanError(null);
                setPlanOpen(true);
              }}
            >
              <Plus className="size-3.5" aria-hidden />
              {t("addPlannedItem")}
            </Button>
          ) : null}
        </div>

        {plannedQuery.isLoading ? (
          <Card className="h-20 animate-pulse" />
        ) : plannedItems.length === 0 ? (
          <p className="text-caption text-muted-foreground">{t("noPlannedItems")}</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th className="py-2 pe-2 text-start font-medium">{t("itemLabel")}</th>
                  <th className="py-2 pe-2 text-start font-medium">{t("expectedDate")}</th>
                  <th className="py-2 pe-2 text-start font-medium">{t("amount")}</th>
                  <th className="py-2 pe-2 text-start font-medium">{t("status")}</th>
                  {canPlan ? <th className="py-2 text-end font-medium">{t("actions")}</th> : null}
                </tr>
              </thead>
              <tbody>
                {plannedItems.map((item) => (
                  <tr key={item.id} className="border-b border-border/60 last:border-0">
                    <td className="py-2 pe-2">
                      <div className="font-medium text-foreground">{item.label}</div>
                      <div className="text-caption text-muted-foreground">
                        {item.direction} · {item.category}
                      </div>
                    </td>
                    <td className="num py-2 pe-2 text-caption text-muted-foreground">
                      {formatDateValue(item.expectedDate, { locale, numerals })}
                    </td>
                    <td className="num py-2 pe-2">
                      {formatCurrency(item.amount, item.currency || currency, { locale, numerals })}
                    </td>
                    <td className="py-2 pe-2">
                      <StatusChip
                        tone={item.status === "realized" ? "ok" : item.status === "cancelled" ? "neutral" : "info"}
                      >
                        {item.status}
                      </StatusChip>
                    </td>
                    {canPlan ? (
                      <td className="py-2 text-end">
                        {item.status === "planned" || item.status === "open" ? (
                          <div className="inline-flex gap-1">
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={realizePlanMutation.isPending}
                              onClick={() => realizePlanMutation.mutate(item.id)}
                            >
                              {t("realize")}
                            </Button>
                            <Button
                              size="sm"
                              variant="ghost"
                              disabled={cancelPlanMutation.isPending}
                              onClick={() => cancelPlanMutation.mutate(item.id)}
                            >
                              {tCommon("cancel")}
                            </Button>
                          </div>
                        ) : null}
                      </td>
                    ) : null}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      <ConfirmDialog
        open={commitOpen}
        onOpenChange={setCommitOpen}
        title={t("addCommitment")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={createCommitMutation.isPending}
        disabled={!commitCounterparty.trim() || !(Number(commitAmount) > 0)}
        onConfirm={() => createCommitMutation.mutate()}
      >
        <div className="space-y-3">
          {commitError ? <InfoBanner tone="danger">{commitError}</InfoBanner> : null}
          <Field id="cm-party" label={t("counterparty")} required>
            <Input id="cm-party" value={commitCounterparty} onChange={(e) => setCommitCounterparty(e.target.value)} />
          </Field>
          <Field id="cm-ref" label={t("referenceNumber")}>
            <Input id="cm-ref" value={commitRef} onChange={(e) => setCommitRef(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="cm-amount" label={t("amount")} required>
              <Input id="cm-amount" type="number" className="num" value={commitAmount} onChange={(e) => setCommitAmount(e.target.value)} />
            </Field>
            <Field id="cm-date" label={t("expectedDate")} required>
              <Input id="cm-date" type="date" value={commitDate} onChange={(e) => setCommitDate(e.target.value)} />
            </Field>
          </div>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={planOpen}
        onOpenChange={setPlanOpen}
        title={t("addPlannedItem")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={createPlanMutation.isPending}
        disabled={!planLabel.trim() || !(Number(planAmount) > 0)}
        onConfirm={() => createPlanMutation.mutate()}
      >
        <div className="space-y-3">
          {planError ? <InfoBanner tone="danger">{planError}</InfoBanner> : null}
          <Field id="pi-label" label={t("itemLabel")} required>
            <Input id="pi-label" value={planLabel} onChange={(e) => setPlanLabel(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="pi-dir" label={t("direction")}>
              <Select id="pi-dir" value={planDirection} onChange={(e) => setPlanDirection(e.target.value)}>
                <option value="inflow">{t("inflow")}</option>
                <option value="outflow">{t("outflow")}</option>
              </Select>
            </Field>
            <Field id="pi-cat" label={t("category")}>
              <Input id="pi-cat" value={planCategory} onChange={(e) => setPlanCategory(e.target.value)} />
            </Field>
          </div>
          <div className="grid gap-3 sm:grid-cols-3">
            <Field id="pi-amount" label={t("amount")} required>
              <Input id="pi-amount" type="number" className="num" value={planAmount} onChange={(e) => setPlanAmount(e.target.value)} />
            </Field>
            <Field id="pi-date" label={t("expectedDate")} required>
              <Input id="pi-date" type="date" value={planDate} onChange={(e) => setPlanDate(e.target.value)} />
            </Field>
            <Field id="pi-conf" label={t("confidence")}>
              <Select id="pi-conf" value={planConfidence} onChange={(e) => setPlanConfidence(e.target.value)}>
                <option value="certain">certain</option>
                <option value="expected">expected</option>
                <option value="tentative">tentative</option>
              </Select>
            </Field>
          </div>
        </div>
      </ConfirmDialog>
    </div>
  );
}
