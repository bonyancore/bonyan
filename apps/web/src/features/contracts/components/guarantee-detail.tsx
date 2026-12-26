"use client";

import { useState } from "react";
import { useMutation } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Drawer } from "@/components/ui/drawer";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { callGuarantee, releaseGuarantee, renewGuarantee, updateGuarantee } from "../api";
import { useGuarantee } from "../queries";

function label(value: string | null | undefined): string {
  if (!value) return "—";
  return value.replaceAll("_", " ");
}

export function GuaranteeDetail({ id }: { id: string }) {
  const t = useTranslations("contracts");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const { can } = useAuth();
  const canManage = can(PERMISSIONS.CONTRACTS_GUARANTEE_MANAGE);
  const { data, isLoading, isError, refetch } = useGuarantee(id);

  const [actionError, setActionError] = useState<string | null>(null);
  const [editOpen, setEditOpen] = useState(false);
  const [editBankRef, setEditBankRef] = useState("");
  const [editAmount, setEditAmount] = useState("");
  const [editIssueDate, setEditIssueDate] = useState("");
  const [editExpiryDate, setEditExpiryDate] = useState("");
  const [editReduces, setEditReduces] = useState(false);

  const [renewOpen, setRenewOpen] = useState(false);
  const [newExpiryDate, setNewExpiryDate] = useState("");
  const [newAmount, setNewAmount] = useState("");
  const [newBankRef, setNewBankRef] = useState("");
  const [renewNote, setRenewNote] = useState("");

  const [releaseOpen, setReleaseOpen] = useState(false);
  const [releaseDate, setReleaseDate] = useState(new Date().toISOString().slice(0, 10));
  const [releaseFileId, setReleaseFileId] = useState("");
  const [releaseReason, setReleaseReason] = useState("");

  const [callOpen, setCallOpen] = useState(false);
  const [callReason, setCallReason] = useState("");
  const [callFileId, setCallFileId] = useState("");

  const updateMutation = useMutation({
    mutationFn: (rowVersion: number) =>
      updateGuarantee(
        id,
        {
          bankRef: editBankRef.trim() || null,
          amount: editAmount.trim() ? Number(editAmount) : null,
          issueDate: editIssueDate || null,
          expiryDate: editExpiryDate || null,
          reducesWithAdvance: editReduces,
        },
        String(rowVersion),
      ),
    onSuccess: () => {
      setEditOpen(false);
      setActionError(null);
      void refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const renewMutation = useMutation({
    mutationFn: (rowVersion: number) =>
      renewGuarantee(
        id,
        {
          newExpiryDate,
          newAmount: newAmount.trim() ? Number(newAmount) : null,
          newBankRef: newBankRef.trim() || null,
          note: renewNote.trim() || null,
        },
        String(rowVersion),
      ),
    onSuccess: () => {
      setRenewOpen(false);
      setActionError(null);
      void refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const releaseMutation = useMutation({
    mutationFn: (rowVersion: number) =>
      releaseGuarantee(
        id,
        {
          releaseDate,
          fileId: releaseFileId.trim(),
          reason: releaseReason.trim() || null,
        },
        String(rowVersion),
      ),
    onSuccess: () => {
      setReleaseOpen(false);
      setActionError(null);
      void refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const callMutation = useMutation({
    mutationFn: (rowVersion: number) =>
      callGuarantee(
        id,
        {
          reason: callReason.trim(),
          fileId: callFileId.trim() || null,
        },
        String(rowVersion),
      ),
    onSuccess: () => {
      setCallOpen(false);
      setActionError(null);
      void refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  if (isLoading) {
    return <p className="text-caption text-muted-foreground">{t("loading")}</p>;
  }
  if (isError || !data) {
    return (
      <EmptyState title={t("guaranteeDetailTitle")} description={t("guaranteeNotFound")} />
    );
  }

  const statusNorm = data.status.toLowerCase();
  const canRenewOrRelease = canManage && (statusNorm === "active" || statusNorm === "expiring");
  const canCall = canManage && statusNorm === "active";

  const rows: Array<[string, string]> = [
    [t("guaranteeNumber"), data.guaranteeNumber],
    [t("guaranteeType"), label(data.guaranteeType)],
    [t("status"), label(data.status)],
    [t("bankRef"), data.bankRef],
    [t("currency"), data.currency],
    [t("amount"), data.amount == null ? "—" : formatCurrency(data.amount, data.currency)],
    [t("currentAmount"), data.currentAmount == null ? "—" : formatCurrency(data.currentAmount, data.currency)],
    [t("issueDate"), formatDateValue(data.issueDate)],
    [t("expiryDate"), formatDateValue(data.expiryDate)],
    [t("releaseDate"), data.releaseDate ? formatDateValue(data.releaseDate) : "—"],
  ];

  return (
    <div className="flex flex-col gap-4">
      <PageHeader
        title={t("guaranteeDetailTitle")}
        subtitle={t("guaranteeDetailSubtitle")}
        actions={
          <div className="flex flex-wrap gap-2">
            {canManage ? (
              <Button
                size="sm"
                variant="outline"
                onClick={() => {
                  setEditBankRef(data.bankRef);
                  setEditAmount(data.amount != null ? String(data.amount) : "");
                  setEditIssueDate(data.issueDate?.slice(0, 10) ?? "");
                  setEditExpiryDate(data.expiryDate?.slice(0, 10) ?? "");
                  setEditReduces(data.reducesWithAdvance);
                  setEditOpen(true);
                }}
              >
                {t("editGuarantee")}
              </Button>
            ) : null}
            {canRenewOrRelease ? (
              <>
                <Button
                  size="sm"
                  onClick={() => {
                    setNewExpiryDate(data.expiryDate?.slice(0, 10) ?? "");
                    setNewAmount(data.amount != null ? String(data.amount) : "");
                    setNewBankRef("");
                    setRenewNote("");
                    setRenewOpen(true);
                  }}
                >
                  {t("renewGuarantee")}
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setReleaseDate(new Date().toISOString().slice(0, 10));
                    setReleaseFileId(data.fileId ?? "");
                    setReleaseReason("");
                    setReleaseOpen(true);
                  }}
                >
                  {t("releaseGuarantee")}
                </Button>
              </>
            ) : null}
            {canCall ? (
              <Button
                size="sm"
                variant="danger"
                onClick={() => {
                  setCallReason("");
                  setCallFileId(data.fileId ?? "");
                  setCallOpen(true);
                }}
              >
                {t("callGuarantee")}
              </Button>
            ) : null}
          </div>
        }
      />
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      <Card className="p-4">
        <dl className="grid gap-3 sm:grid-cols-2">
          {rows.map(([name, value]) => (
            <div key={name} className="flex flex-col gap-0.5">
              <dt className="text-caption text-muted-foreground">{name}</dt>
              <dd className="text-body">{value}</dd>
            </div>
          ))}
        </dl>
      </Card>

      <Drawer
        open={editOpen}
        onOpenChange={setEditOpen}
        title={t("editGuaranteeTitle")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={() => setEditOpen(false)}>
              {tCommon("cancel")}
            </Button>
            <Button disabled={updateMutation.isPending} onClick={() => updateMutation.mutate(data.rowVersion)}>
              {t("saveChanges")}
            </Button>
          </div>
        }
      >
        <div className="space-y-3">
          <Field id="g-edit-ref" label={t("bankRef")}>
            <Input id="g-edit-ref" value={editBankRef} onChange={(e) => setEditBankRef(e.target.value)} />
          </Field>
          <Field id="g-edit-amount" label={t("amount")}>
            <Input id="g-edit-amount" type="number" className="num" value={editAmount} onChange={(e) => setEditAmount(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="g-edit-issue" label={t("issueDate")}>
              <Input id="g-edit-issue" type="date" value={editIssueDate} onChange={(e) => setEditIssueDate(e.target.value)} />
            </Field>
            <Field id="g-edit-expiry" label={t("expiryDate")}>
              <Input id="g-edit-expiry" type="date" value={editExpiryDate} onChange={(e) => setEditExpiryDate(e.target.value)} />
            </Field>
          </div>
          <label className="flex items-center gap-2 text-ui">
            <input type="checkbox" checked={editReduces} onChange={(e) => setEditReduces(e.target.checked)} />
            {t("reducesWithAdvance")}
          </label>
        </div>
      </Drawer>

      <ConfirmDialog
        open={renewOpen}
        onOpenChange={setRenewOpen}
        title={t("renewGuaranteeTitle")}
        confirmLabel={t("renewGuarantee")}
        cancelLabel={tCommon("cancel")}
        loading={renewMutation.isPending}
        disabled={!newExpiryDate}
        onConfirm={() => renewMutation.mutate(data.rowVersion)}
      >
        <div className="space-y-3">
          <Field id="g-renew-expiry" label={t("newExpiryDate")} required>
            <Input id="g-renew-expiry" type="date" value={newExpiryDate} onChange={(e) => setNewExpiryDate(e.target.value)} />
          </Field>
          <Field id="g-renew-amount" label={t("newAmount")}>
            <Input id="g-renew-amount" type="number" className="num" value={newAmount} onChange={(e) => setNewAmount(e.target.value)} />
          </Field>
          <Field id="g-renew-ref" label={t("newBankRef")}>
            <Input id="g-renew-ref" value={newBankRef} onChange={(e) => setNewBankRef(e.target.value)} />
          </Field>
          <Field id="g-renew-note" label={t("note")}>
            <Textarea id="g-renew-note" value={renewNote} onChange={(e) => setRenewNote(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={releaseOpen}
        onOpenChange={setReleaseOpen}
        title={t("releaseGuaranteeTitle")}
        confirmLabel={t("releaseGuarantee")}
        cancelLabel={tCommon("cancel")}
        loading={releaseMutation.isPending}
        disabled={!releaseDate || !releaseFileId.trim()}
        onConfirm={() => releaseMutation.mutate(data.rowVersion)}
      >
        <div className="space-y-3">
          <Field id="g-release-date" label={t("releaseDate")} required>
            <Input id="g-release-date" type="date" value={releaseDate} onChange={(e) => setReleaseDate(e.target.value)} />
          </Field>
          <Field id="g-release-file" label={t("fileId")} required>
            <Input id="g-release-file" dir="ltr" value={releaseFileId} onChange={(e) => setReleaseFileId(e.target.value)} />
          </Field>
          <Field id="g-release-reason" label={t("reason")}>
            <Textarea id="g-release-reason" value={releaseReason} onChange={(e) => setReleaseReason(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={callOpen}
        onOpenChange={setCallOpen}
        title={t("callGuaranteeTitle")}
        confirmLabel={t("callGuarantee")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={callMutation.isPending}
        disabled={!callReason.trim()}
        onConfirm={() => callMutation.mutate(data.rowVersion)}
      >
        <div className="space-y-3">
          <Field id="g-call-reason" label={t("reason")} required>
            <Textarea id="g-call-reason" value={callReason} onChange={(e) => setCallReason(e.target.value)} />
          </Field>
          <Field id="g-call-file" label={t("fileId")}>
            <Input id="g-call-file" dir="ltr" value={callFileId} onChange={(e) => setCallFileId(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>
    </div>
  );
}
