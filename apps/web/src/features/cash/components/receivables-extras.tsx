"use client";

import { useMemo, useState } from "react";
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
  bounceCheque,
  cancelCheque,
  clearCheque,
  createCheque,
  depositCheque,
  getReceivablesAging,
  listCheques,
} from "../api";

interface ReceivablesExtrasProps {
  projectId: string;
  currency: string;
  canManage: boolean;
}

export function ReceivablesExtras({ projectId, currency, canManage }: ReceivablesExtrasProps) {
  const t = useTranslations("cashReceivables");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const tenantId = user?.tenantId;
  const qc = useQueryClient();
  const { push } = useToast();

  const today = new Date().toISOString().slice(0, 10);
  const [chequeOpen, setChequeOpen] = useState(false);
  const [chequeNumber, setChequeNumber] = useState("");
  const [bankName, setBankName] = useState("");
  const [counterpartyName, setCounterpartyName] = useState("");
  const [amount, setAmount] = useState("");
  const [issueDate, setIssueDate] = useState(today);
  const [dueDate, setDueDate] = useState(today);
  const [direction, setDirection] = useState("incoming");
  const [chequeError, setChequeError] = useState<string | null>(null);

  const chequesKey = tenantQueryKey(tenantId, "cash-cheques", projectId);
  const agingKey = tenantQueryKey(tenantId, "cash-aging-receivables", projectId);

  const agingQuery = useQuery({
    queryKey: agingKey,
    queryFn: ({ signal }) => getReceivablesAging(projectId, signal),
    enabled: Boolean(tenantId && projectId),
  });

  const chequesQuery = useQuery({
    queryKey: chequesKey,
    queryFn: ({ signal }) => listCheques(projectId, signal),
    enabled: Boolean(tenantId && projectId),
  });

  const agingBars = useMemo(() => {
    const data = agingQuery.data;
    if (!data) {
      return [];
    }
    if (Array.isArray(data.buckets) && data.buckets.length > 0) {
      return data.buckets.map((b, idx) => ({
        key: `${idx}-${b.label ?? b.bucket ?? "bucket"}`,
        label: b.label ?? b.bucket ?? "—",
        amount: Number(b.amount ?? b.totalAmount ?? 0),
        count: b.count ?? null,
      }));
    }
    const flat: { key: string; label: string; amount: number; count: number | null }[] = [
      { key: "current", label: t("agingCurrent"), amount: Number(data.current ?? 0), count: null },
      { key: "1-30", label: t("aging1To30"), amount: Number(data.days1To30 ?? 0), count: null },
      { key: "31-60", label: t("aging31To60"), amount: Number(data.days31To60 ?? 0), count: null },
      { key: "61-90", label: t("aging61To90"), amount: Number(data.days61To90 ?? 0), count: null },
      { key: "90+", label: t("agingOver90"), amount: Number(data.over90 ?? 0), count: null },
    ];
    return flat;
  }, [agingQuery.data, t]);

  const maxAging = useMemo(
    () => Math.max(1, ...agingBars.map((b) => Math.abs(b.amount))),
    [agingBars],
  );

  const createChequeMutation = useMutation({
    mutationFn: () =>
      createCheque({
        projectId,
        direction,
        chequeNumber: chequeNumber.trim(),
        bankName: bankName.trim(),
        counterpartyName: counterpartyName.trim(),
        amount: Number(amount) || 0,
        currency: currency || "SAR",
        issueDate,
        dueDate,
      }),
    onSuccess: () => {
      setChequeOpen(false);
      setChequeNumber("");
      setBankName("");
      setCounterpartyName("");
      setAmount("");
      setChequeError(null);
      push(t("chequeCreatedOk"), "ok");
      void qc.invalidateQueries({ queryKey: chequesKey });
    },
    onError: (err) => setChequeError(tErrors(resolveErrorKey(err))),
  });

  const depositMutation = useMutation({
    mutationFn: (id: string) => depositCheque(id),
    onSuccess: () => void qc.invalidateQueries({ queryKey: chequesKey }),
  });

  const clearMutation = useMutation({
    mutationFn: (id: string) => clearCheque(id),
    onSuccess: () => void qc.invalidateQueries({ queryKey: chequesKey }),
  });

  const bounceMutation = useMutation({
    mutationFn: (id: string) => bounceCheque(id),
    onSuccess: () => void qc.invalidateQueries({ queryKey: chequesKey }),
  });

  const cancelMutation = useMutation({
    mutationFn: (id: string) => cancelCheque(id),
    onSuccess: () => void qc.invalidateQueries({ queryKey: chequesKey }),
  });

  const cheques = chequesQuery.data ?? [];
  const agingCurrency = agingQuery.data?.currency ?? currency;

  return (
    <div className="grid gap-4 lg:grid-cols-2">
      <Card className="space-y-3 p-4">
        <Overline>{t("agingTitle")}</Overline>
        {agingQuery.isLoading ? (
          <Card className="h-32 animate-pulse" />
        ) : agingQuery.isError ? (
          <InfoBanner tone="danger">{tErrors(resolveErrorKey(agingQuery.error))}</InfoBanner>
        ) : agingBars.length === 0 ? (
          <p className="text-caption text-muted-foreground">{t("agingEmpty")}</p>
        ) : (
          <div className="space-y-3">
            {agingBars.map((bar, idx) => {
              const pct = Math.min(100, Math.round((Math.abs(bar.amount) / maxAging) * 100));
              const tone =
                idx >= 3 ? "bg-destructive" : idx === 2 ? "bg-warn-700" : "bg-primary";
              return (
                <div key={bar.key} className="space-y-1">
                  <div className="flex items-center justify-between gap-2 text-caption">
                    <span className="font-medium text-foreground">{bar.label}</span>
                    <span className="num text-muted-foreground">
                      {formatCurrency(bar.amount, agingCurrency, { locale, numerals })}
                      {bar.count != null ? ` (${bar.count})` : ""}
                    </span>
                  </div>
                  <div className="h-2.5 w-full overflow-hidden rounded-full bg-muted/50">
                    <div
                      className={`h-full rounded-full ${tone}`}
                      style={{ width: `${pct}%` }}
                    />
                  </div>
                </div>
              );
            })}
          </div>
        )}
      </Card>

      <Card className="space-y-3 p-4">
        <div className="flex items-center justify-between gap-2">
          <Overline>{t("chequesTitle")}</Overline>
          {canManage ? (
            <Button
              size="sm"
              variant="outline"
              onClick={() => {
                setChequeError(null);
                setChequeOpen(true);
              }}
            >
              <Plus className="size-3.5" aria-hidden />
              {t("addCheque")}
            </Button>
          ) : null}
        </div>
        {chequesQuery.isLoading ? (
          <Card className="h-32 animate-pulse" />
        ) : cheques.length === 0 ? (
          <p className="text-caption text-muted-foreground">{t("noCheques")}</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th className="py-2 pe-2 text-start font-medium">{t("chequeNumber")}</th>
                  <th className="py-2 pe-2 text-start font-medium">{t("counterparty")}</th>
                  <th className="py-2 pe-2 text-start font-medium">{t("dueDate")}</th>
                  <th className="py-2 pe-2 text-start font-medium">{t("amount")}</th>
                  <th className="py-2 pe-2 text-start font-medium">{t("status")}</th>
                  {canManage ? <th className="py-2 text-end font-medium">{t("actions")}</th> : null}
                </tr>
              </thead>
              <tbody>
                {cheques.map((c) => (
                  <tr key={c.id} className="border-b border-border/60 last:border-0">
                    <td className="num py-2 pe-2">
                      <div className="font-medium text-foreground">{c.chequeNumber}</div>
                      <div className="text-caption text-muted-foreground">{c.bankName}</div>
                    </td>
                    <td className="py-2 pe-2 text-foreground">{c.counterpartyName}</td>
                    <td className="num py-2 pe-2 text-caption text-muted-foreground">
                      {formatDateValue(c.dueDate, { locale, numerals })}
                    </td>
                    <td className="num py-2 pe-2">
                      {formatCurrency(c.amount, c.currency || currency, { locale, numerals })}
                    </td>
                    <td className="py-2 pe-2">
                      <StatusChip
                        tone={
                          c.status === "cleared"
                            ? "ok"
                            : c.status === "bounced"
                              ? "danger"
                              : c.status === "cancelled"
                                ? "neutral"
                                : "info"
                        }
                      >
                        {c.status}
                      </StatusChip>
                    </td>
                    {canManage ? (
                      <td className="py-2 text-end">
                        <div className="inline-flex flex-wrap justify-end gap-1">
                          {c.status === "held" || c.status === "issued" || c.status === "received" ? (
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={depositMutation.isPending}
                              onClick={() => depositMutation.mutate(c.id)}
                            >
                              {t("chequeDeposit")}
                            </Button>
                          ) : null}
                          {c.status === "deposited" ? (
                            <>
                              <Button
                                size="sm"
                                variant="outline"
                                disabled={clearMutation.isPending}
                                onClick={() => clearMutation.mutate(c.id)}
                              >
                                {t("chequeClear")}
                              </Button>
                              <Button
                                size="sm"
                                variant="ghost"
                                disabled={bounceMutation.isPending}
                                onClick={() => bounceMutation.mutate(c.id)}
                              >
                                {t("chequeBounce")}
                              </Button>
                            </>
                          ) : null}
                          {c.status !== "cleared" && c.status !== "cancelled" && c.status !== "bounced" ? (
                            <Button
                              size="sm"
                              variant="ghost"
                              disabled={cancelMutation.isPending}
                              onClick={() => cancelMutation.mutate(c.id)}
                            >
                              {tCommon("cancel")}
                            </Button>
                          ) : null}
                        </div>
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
        open={chequeOpen}
        onOpenChange={setChequeOpen}
        title={t("addCheque")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={createChequeMutation.isPending}
        disabled={
          !chequeNumber.trim() ||
          !bankName.trim() ||
          !counterpartyName.trim() ||
          !(Number(amount) > 0)
        }
        onConfirm={() => createChequeMutation.mutate()}
      >
        <div className="space-y-3">
          {chequeError ? <InfoBanner tone="danger">{chequeError}</InfoBanner> : null}
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="chq-dir" label={t("chequeDirection")}>
              <Select id="chq-dir" value={direction} onChange={(e) => setDirection(e.target.value)}>
                <option value="incoming">{t("chequeIncoming")}</option>
                <option value="outgoing">{t("chequeOutgoing")}</option>
              </Select>
            </Field>
            <Field id="chq-no" label={t("chequeNumber")} required>
              <Input id="chq-no" value={chequeNumber} onChange={(e) => setChequeNumber(e.target.value)} />
            </Field>
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="chq-bank" label={t("bankName")} required>
              <Input id="chq-bank" value={bankName} onChange={(e) => setBankName(e.target.value)} />
            </Field>
            <Field id="chq-party" label={t("counterparty")} required>
              <Input
                id="chq-party"
                value={counterpartyName}
                onChange={(e) => setCounterpartyName(e.target.value)}
              />
            </Field>
          </div>
          <div className="grid gap-3 sm:grid-cols-3">
            <Field id="chq-amount" label={t("amount")} required>
              <Input
                id="chq-amount"
                type="number"
                className="num"
                value={amount}
                onChange={(e) => setAmount(e.target.value)}
              />
            </Field>
            <Field id="chq-issue" label={t("issueDate")} required>
              <Input id="chq-issue" type="date" value={issueDate} onChange={(e) => setIssueDate(e.target.value)} />
            </Field>
            <Field id="chq-due" label={t("dueDate")} required>
              <Input id="chq-due" type="date" value={dueDate} onChange={(e) => setDueDate(e.target.value)} />
            </Field>
          </div>
        </div>
      </ConfirmDialog>
    </div>
  );
}
