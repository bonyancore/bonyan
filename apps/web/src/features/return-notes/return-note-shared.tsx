"use client";

import { useTranslations } from "next-intl";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Input } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";

export function ReturnNoteStatusChip({ status }: { status: string }) {
  const t = useTranslations("procurementHome");
  const label =
    status === "posted"
      ? t("returnStatusPosted")
      : status === "cancelled"
        ? t("returnStatusCancelled")
        : t("returnStatusDraft");
  const tone = status === "posted" ? "ok" : status === "cancelled" ? "danger" : "info";
  return <StatusChip tone={tone}>{label}</StatusChip>;
}

export function CancelReturnNoteDialog({
  open,
  onOpenChange,
  reason,
  onReasonChange,
  loading,
  onConfirm,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  reason: string;
  onReasonChange: (reason: string) => void;
  loading: boolean;
  onConfirm: () => void;
}) {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  return (
    <ConfirmDialog
      open={open}
      onOpenChange={onOpenChange}
      title={t("cancelReturnNote")}
      confirmLabel={t("cancelReturnNote")}
      cancelLabel={tCommon("cancel")}
      tone="danger"
      loading={loading}
      onConfirm={onConfirm}
    >
      <Field label={t("cancelReason")}>
        <Input value={reason} onChange={(e) => onReasonChange(e.target.value)} />
      </Field>
    </ConfirmDialog>
  );
}
