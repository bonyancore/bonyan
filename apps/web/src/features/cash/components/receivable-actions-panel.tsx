"use client";

import { useState } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Input, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { useToast } from "@/components/ui/toast";
import { useAuth } from "@/features/auth/auth-provider";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatDateValue } from "@/lib/format";
import {
  createReceivableDateOverride,
  createReceivableFollowUp,
  createReceivableWriteOff,
  executeReceivableWriteOff,
  listReceivableFollowUps,
  type Receivable,
} from "../api";

export function ReceivableActionsPanel({
  receivable,
  canManage,
  onUpdated,
}: {
  receivable: Receivable;
  canManage: boolean;
  onUpdated: () => void;
}) {
  const t = useTranslations("cashReceivables");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;
  const { push } = useToast();

  const [actionError, setActionError] = useState<string | null>(null);
  const [overrideOpen, setOverrideOpen] = useState(false);
  const [newExpectedDate, setNewExpectedDate] = useState(receivable.expectedDate);
  const [overrideReason, setOverrideReason] = useState("");

  const [followUpOpen, setFollowUpOpen] = useState(false);
  const [followUpNotes, setFollowUpNotes] = useState("");
  const [nextFollowUpDate, setNextFollowUpDate] = useState("");

  const [writeOffOpen, setWriteOffOpen] = useState(false);
  const [writeOffAmount, setWriteOffAmount] = useState(String(receivable.amountBase));
  const [writeOffReason, setWriteOffReason] = useState("");
  const [pendingWriteOffId, setPendingWriteOffId] = useState<string | null>(null);

  const followUpsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "cash", "receivable-follow-ups", receivable.id),
    queryFn: ({ signal }) => listReceivableFollowUps(receivable.id, signal),
    enabled: Boolean(tenantId && receivable.id),
  });

  const overrideMutation = useMutation({
    mutationFn: () =>
      createReceivableDateOverride(receivable.id, {
        newExpectedDate,
        reason: overrideReason.trim(),
      }),
    onSuccess: () => {
      setOverrideOpen(false);
      setOverrideReason("");
      setActionError(null);
      push(t("dateOverriddenOk"), "ok");
      onUpdated();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const followUpMutation = useMutation({
    mutationFn: () =>
      createReceivableFollowUp(receivable.id, {
        notes: followUpNotes.trim() || null,
        nextFollowUpDate: nextFollowUpDate || null,
      }),
    onSuccess: () => {
      setFollowUpOpen(false);
      setFollowUpNotes("");
      setNextFollowUpDate("");
      setActionError(null);
      push(t("followUpAddedOk"), "ok");
      void followUpsQuery.refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const writeOffMutation = useMutation({
    mutationFn: () =>
      createReceivableWriteOff(receivable.id, {
        amountBase: writeOffAmount ? Number(writeOffAmount) : null,
        reason: writeOffReason.trim(),
      }),
    onSuccess: (created) => {
      setWriteOffOpen(false);
      setWriteOffReason("");
      setActionError(null);
      if (created?.id) setPendingWriteOffId(created.id);
      push(t("writeOffCreatedOk"), "ok");
      onUpdated();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const executeWriteOffMutation = useMutation({
    mutationFn: (id: string) => executeReceivableWriteOff(id),
    onSuccess: () => {
      setPendingWriteOffId(null);
      setActionError(null);
      push(t("writeOffExecutedOk"), "ok");
      onUpdated();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const followUps = followUpsQuery.data ?? [];

  return (
    <Card className="space-y-3 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Overline>{t("followUps")}</Overline>
        {canManage ? (
          <div className="flex flex-wrap gap-2">
            <Button size="sm" variant="outline" onClick={() => { setNewExpectedDate(receivable.expectedDate); setOverrideOpen(true); }}>
              {t("overrideDate")}
            </Button>
            <Button size="sm" variant="outline" onClick={() => setFollowUpOpen(true)}>
              {t("addFollowUp")}
            </Button>
            {!receivable.received ? (
              <Button size="sm" variant="ghost" onClick={() => setWriteOffOpen(true)}>
                {t("writeOff")}
              </Button>
            ) : null}
            {pendingWriteOffId ? (
              <Button size="sm" variant="danger" disabled={executeWriteOffMutation.isPending} onClick={() => executeWriteOffMutation.mutate(pendingWriteOffId)}>
                {t("executeWriteOff")}
              </Button>
            ) : null}
          </div>
        ) : null}
      </div>

      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

      {followUps.length > 0 ? (
        <ul className="divide-y text-caption">
          {followUps.map((f) => (
            <li key={f.id} className="flex flex-wrap items-center justify-between gap-2 py-1.5">
              <span className="text-foreground">{f.notes ?? f.status ?? "—"}</span>
              {f.nextFollowUpDate ? (
                <span className="num text-muted-foreground">
                  {formatDateValue(f.nextFollowUpDate, { locale, numerals })}
                </span>
              ) : null}
            </li>
          ))}
        </ul>
      ) : null}

      <ConfirmDialog
        open={overrideOpen}
        onOpenChange={setOverrideOpen}
        title={t("overrideDate")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={overrideMutation.isPending}
        disabled={!newExpectedDate || !overrideReason.trim()}
        onConfirm={() => overrideMutation.mutate()}
      >
        <div className="space-y-3">
          <Field id="recv-override-date" label={t("newExpectedDate")} required>
            <Input id="recv-override-date" type="date" value={newExpectedDate} onChange={(e) => setNewExpectedDate(e.target.value)} />
          </Field>
          <Field id="recv-override-reason" label={t("reason")} required>
            <Textarea id="recv-override-reason" value={overrideReason} onChange={(e) => setOverrideReason(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={followUpOpen}
        onOpenChange={setFollowUpOpen}
        title={t("addFollowUp")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={followUpMutation.isPending}
        onConfirm={() => followUpMutation.mutate()}
      >
        <div className="space-y-3">
          <Field id="recv-fu-notes" label={t("followUpNotes")}>
            <Textarea id="recv-fu-notes" value={followUpNotes} onChange={(e) => setFollowUpNotes(e.target.value)} />
          </Field>
          <Field id="recv-fu-next" label={t("nextFollowUpDate")}>
            <Input id="recv-fu-next" type="date" value={nextFollowUpDate} onChange={(e) => setNextFollowUpDate(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={writeOffOpen}
        onOpenChange={setWriteOffOpen}
        title={t("writeOff")}
        confirmLabel={t("writeOff")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={writeOffMutation.isPending}
        disabled={!writeOffReason.trim()}
        onConfirm={() => writeOffMutation.mutate()}
      >
        <div className="space-y-3">
          <Field id="recv-wo-amount" label={t("writeOffAmount")}>
            <Input id="recv-wo-amount" type="number" className="num" value={writeOffAmount} onChange={(e) => setWriteOffAmount(e.target.value)} />
          </Field>
          <Field id="recv-wo-reason" label={t("reason")} required>
            <Textarea id="recv-wo-reason" value={writeOffReason} onChange={(e) => setWriteOffReason(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>
    </Card>
  );
}
