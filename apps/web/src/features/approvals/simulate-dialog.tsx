"use client";

import { useState, type FormEvent } from "react";
import * as Dialog from "@radix-ui/react-dialog";
import { X } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useActiveProject } from "@/features/projects/active-project";
import { useUserDirectory } from "@/features/users/use-user-directory";
import { resolveErrorKey } from "@/lib/api/errors";
import { useSimulateApprovalPolicy } from "./mutations";
import { getRecordTypeLabel } from "./policy-sentence";
import type { ApprovalSimulationResponse } from "./types";

const RECORD_TYPES = [
  "purchase_order",
  "payment_certificate",
  "change_order",
  "site_request",
  "invoice",
  "contract",
] as const;

export function SimulateDialog({
  open,
  onOpenChange,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const t = useTranslations("approvals");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { activeProject } = useActiveProject();
  const { resolveUserName } = useUserDirectory();
  const simulate = useSimulateApprovalPolicy();

  const [recordType, setRecordType] = useState<string>("purchase_order");
  const [amount, setAmount] = useState("75000");
  const [currency, setCurrency] = useState(activeProject?.contractCurrency ?? "SAR");
  const [onDate, setOnDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [result, setResult] = useState<ApprovalSimulationResponse | null>(null);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setError(null);
    setResult(null);
    try {
      const res = await simulate.mutateAsync({
        recordType,
        amount: Number(amount) || 0,
        currency: currency.trim() || "SAR",
        projectId: activeProject?.id ?? null,
        trade: null,
        onDate: onDate || null,
      });
      setResult(res);
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    }
  };

  return (
    <Dialog.Root open={open} onOpenChange={onOpenChange}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-50 bg-ink-950/40 backdrop-blur-[1px]" />
        <Dialog.Content className="fixed start-1/2 top-1/2 z-50 w-[calc(100%-2rem)] max-w-lg -translate-x-1/2 -translate-y-1/2 rounded-lg bg-card p-6 text-card-foreground shadow-lg outline-none rtl:translate-x-1/2">
          <div className="flex items-start justify-between gap-4">
            <div>
              <Dialog.Title className="text-h2 text-foreground">
                {t("simulateTitle")}
              </Dialog.Title>
              <div className="mt-1">
                <StatusChip tone="info">{t("simulateBadge")}</StatusChip>
              </div>
            </div>
            <Dialog.Close
              aria-label={tCommon("cancel")}
              className="rounded-md p-1.5 text-muted-foreground hover:bg-hover hover:text-foreground"
            >
              <X className="size-4" aria-hidden />
            </Dialog.Close>
          </div>

          <form onSubmit={handleSubmit} className="mt-4 space-y-4">
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <Field id="sim-record-type" label={t("recordTypeLabel")} required>
                <Select
                  id="sim-record-type"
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
              <Field id="sim-amount" label={t("amountLabel")} required>
                <Input
                  id="sim-amount"
                  type="number"
                  min="0"
                  className="num"
                  value={amount}
                  onChange={(e) => setAmount(e.target.value)}
                  required
                />
              </Field>
            </div>

            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <Field id="sim-currency" label={t("currencyLabel")} required>
                <Input
                  id="sim-currency"
                  value={currency}
                  onChange={(e) => setCurrency(e.target.value)}
                  required
                />
              </Field>
              <Field id="sim-date" label={t("onDateLabel")}>
                <Input
                  id="sim-date"
                  type="date"
                  className="num"
                  value={onDate}
                  onChange={(e) => setOnDate(e.target.value)}
                />
              </Field>
            </div>

            {error ? <InfoBanner tone="danger">{error}</InfoBanner> : null}

            {result ? (
              <Card className="bg-sand-100/70 p-4">
                {result.policyCode ? (
                  <div className="space-y-2">
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-caption text-muted-foreground">
                        {t("matchedPolicy")}
                      </span>
                      <StatusChip tone="ok">
                        <span className="num">
                          {result.policyCode} · v{result.policyVersion ?? 1}
                        </span>
                      </StatusChip>
                    </div>
                    <div>
                      <span className="text-caption text-muted-foreground">
                        {t("approversLabel")}:
                      </span>
                      <div className="mt-1 flex flex-wrap gap-1.5">
                        {result.approverIds.length > 0 ? (
                          result.approverIds.map((id) => (
                            <StatusChip key={id} tone="neutral">
                              {resolveUserName(id)}
                            </StatusChip>
                          ))
                        ) : (
                          <span className="text-caption text-muted-foreground">—</span>
                        )}
                      </div>
                    </div>
                  </div>
                ) : (
                  <p className="text-ui text-muted-foreground">
                    {result.message || t("noMatch")}
                  </p>
                )}
              </Card>
            ) : null}

            <div className="flex items-center justify-end gap-2 pt-2">
              <Button variant="outline" onClick={() => onOpenChange(false)}>
                {tCommon("cancel")}
              </Button>
              <Button type="submit" disabled={simulate.isPending}>
                {simulate.isPending ? t("runningSimulation") : t("runSimulation")}
              </Button>
            </div>
          </form>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
