"use client";

import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { AlertTriangle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Drawer } from "@/components/ui/drawer";
import { Field, Input, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { useCan } from "@/features/authorization/hooks/use-can";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { approveVariation, rejectVariation, submitVariation, updateVariation } from "../api";
import { contractKeys } from "../keys";
import { useVariation } from "../queries";

export function VariationOrderDetail({ id }: { id: string }) {
  const t = useTranslations("contracts");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const qc = useQueryClient();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;
  const canView = useCan(PERMISSIONS.CONTRACTS_VARIATION_VIEW);
  const canManage = useCan(PERMISSIONS.CONTRACTS_VARIATION_MANAGE);
  const canApprove = useCan(PERMISSIONS.CONTRACTS_VARIATION_APPROVE);
  const query = useVariation(id);

  const [actionError, setActionError] = useState<string | null>(null);
  const [editOpen, setEditOpen] = useState(false);
  const [editTitle, setEditTitle] = useState("");
  const [editDescription, setEditDescription] = useState("");
  const [editType, setEditType] = useState("");
  const [editAmount, setEditAmount] = useState("");
  const [editTimeImpact, setEditTimeImpact] = useState("");
  const [editRefDoc, setEditRefDoc] = useState("");
  const [approveOpen, setApproveOpen] = useState(false);
  const [approvedAmount, setApprovedAmount] = useState("");
  const [approveReason, setApproveReason] = useState("");
  const [rejectOpen, setRejectOpen] = useState(false);
  const [rejectReason, setRejectReason] = useState("");

  const invalidate = () => {
    void qc.invalidateQueries({ queryKey: contractKeys.variation(tenantId, id) });
    if (query.data?.contractId) {
      void qc.invalidateQueries({
        queryKey: contractKeys.variations(tenantId, query.data.contractId),
      });
    }
  };

  const submitMutation = useMutation({
    mutationFn: (rowVersion: number) => submitVariation(id, String(rowVersion)),
    onSuccess: () => {
      setActionError(null);
      invalidate();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const updateMutation = useMutation({
    mutationFn: (rowVersion: number) =>
      updateVariation(
        id,
        {
          title: editTitle.trim() || null,
          description: editDescription.trim() || null,
          variationType: editType.trim() || null,
          estimatedAmount: editAmount.trim() ? Number(editAmount) : null,
          timeImpactDays: editTimeImpact.trim() ? Number(editTimeImpact) : null,
          referenceDoc: editRefDoc.trim() || null,
        },
        String(rowVersion),
      ),
    onSuccess: () => {
      setEditOpen(false);
      setActionError(null);
      invalidate();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const approveMutation = useMutation({
    mutationFn: (rowVersion: number) =>
      approveVariation(
        id,
        {
          approvedAmount: approvedAmount.trim() ? Number(approvedAmount) : null,
          reason: approveReason.trim() || null,
        },
        String(rowVersion),
      ),
    onSuccess: () => {
      setApproveOpen(false);
      setApprovedAmount("");
      setApproveReason("");
      setActionError(null);
      invalidate();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const rejectMutation = useMutation({
    mutationFn: (rowVersion: number) =>
      rejectVariation(id, { reason: rejectReason.trim() }, String(rowVersion)),
    onSuccess: () => {
      setRejectOpen(false);
      setRejectReason("");
      setActionError(null);
      invalidate();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  if (!canView) {
    return (
      <>
        <PageHeader title={t("variationDetailTitle")} subtitle={t("variationDetailSubtitle")} />
        <InfoBanner tone="danger">{t("variationPermissionDenied")}</InfoBanner>
      </>
    );
  }

  if (query.isLoading) {
    return <Card className="h-40 animate-pulse" />;
  }
  if (query.isError || !query.data) {
    return (
      <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
        <div className="flex items-center gap-2 text-ui text-danger-900">
          <AlertTriangle className="h-4 w-4" />
          <span role="alert">{tErrors(resolveErrorKey(query.error))}</span>
        </div>
      </Card>
    );
  }

  const v = query.data;
  const statusNorm = v.status.toLowerCase();

  return (
    <>
      <PageHeader
        title={v.variationNumber}
        subtitle={v.title}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: t("title"), href: "/contracts" },
          { label: v.contractId, href: `/contracts/${v.contractId}` },
          { label: t("variationsTitle"), href: `/contracts/${v.contractId}/variations` },
          { label: v.variationNumber },
        ]}
        actions={
          <div className="flex flex-wrap gap-2">
            {canManage && statusNorm === "draft" ? (
              <>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setEditTitle(v.title);
                    setEditDescription(v.description ?? "");
                    setEditType(v.variationType);
                    setEditAmount(v.estimatedAmount != null ? String(v.estimatedAmount) : "");
                    setEditTimeImpact(v.timeImpactDays != null ? String(v.timeImpactDays) : "");
                    setEditRefDoc(v.referenceDoc ?? "");
                    setEditOpen(true);
                  }}
                >
                  {t("editVariation")}
                </Button>
                <Button
                  size="sm"
                  disabled={submitMutation.isPending}
                  onClick={() => submitMutation.mutate(v.rowVersion)}
                >
                  {t("variationSubmit")}
                </Button>
              </>
            ) : null}
            {canApprove && statusNorm === "submitted" ? (
              <>
                <Button
                  size="sm"
                  onClick={() => {
                    setApprovedAmount(v.estimatedAmount != null ? String(v.estimatedAmount) : "");
                    setApproveReason("");
                    setApproveOpen(true);
                  }}
                >
                  {t("variationApprove")}
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  onClick={() => {
                    setRejectReason("");
                    setRejectOpen(true);
                  }}
                >
                  {t("variationReject")}
                </Button>
              </>
            ) : null}
          </div>
        }
      />
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      <Card className="grid gap-4 p-4 text-ui sm:grid-cols-2 lg:grid-cols-3">
        <div>
          <span className="block text-caption text-muted-foreground">{t("status")}</span>
          <span>{v.status}</span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("variationType")}</span>
          <span>{v.variationType}</span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("estimatedAmount")}</span>
          <span className="num">
            {v.estimatedAmount != null ? formatCurrency(v.estimatedAmount, v.currency, { locale, numerals }) : "—"}
          </span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("approvedAmount")}</span>
          <span className="num">
            {v.approvedAmount != null ? formatCurrency(v.approvedAmount, v.currency, { locale, numerals }) : "—"}
          </span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("timeImpactDays")}</span>
          <span className="num">{v.timeImpactDays ?? "—"}</span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("referenceDoc")}</span>
          <span>{v.referenceDoc ?? "—"}</span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("submittedAt")}</span>
          <span className="num">
            {v.submittedAt ? formatDateValue(v.submittedAt, { locale, numerals, dateStyle: "short" }) : "—"}
          </span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("decidedAt")}</span>
          <span className="num">
            {v.decidedAt ? formatDateValue(v.decidedAt, { locale, numerals, dateStyle: "short" }) : "—"}
          </span>
        </div>
        <div>
          <span className="block text-caption text-muted-foreground">{t("decisionReason")}</span>
          <span>{v.decisionReason ?? "—"}</span>
        </div>
        {v.description ? (
          <div className="sm:col-span-2 lg:col-span-3">
            <span className="block text-caption text-muted-foreground">{t("description")}</span>
            <span>{v.description}</span>
          </div>
        ) : null}
      </Card>

      <Drawer
        open={editOpen}
        onOpenChange={setEditOpen}
        title={t("editVariationTitle")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={() => setEditOpen(false)}>
              {tCommon("cancel")}
            </Button>
            <Button
              disabled={updateMutation.isPending || !editTitle.trim()}
              onClick={() => updateMutation.mutate(v.rowVersion)}
            >
              {t("saveChanges")}
            </Button>
          </div>
        }
      >
        <div className="space-y-3">
          <Field id="vo-edit-title" label={t("titleField")} required>
            <Input id="vo-edit-title" value={editTitle} onChange={(e) => setEditTitle(e.target.value)} />
          </Field>
          <Field id="vo-edit-type" label={t("variationType")}>
            <Input id="vo-edit-type" value={editType} onChange={(e) => setEditType(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="vo-edit-amount" label={t("estimatedAmount")}>
              <Input
                id="vo-edit-amount"
                type="number"
                className="num"
                value={editAmount}
                onChange={(e) => setEditAmount(e.target.value)}
              />
            </Field>
            <Field id="vo-edit-days" label={t("timeImpactDays")}>
              <Input
                id="vo-edit-days"
                type="number"
                className="num"
                value={editTimeImpact}
                onChange={(e) => setEditTimeImpact(e.target.value)}
              />
            </Field>
          </div>
          <Field id="vo-edit-ref" label={t("referenceDoc")}>
            <Input id="vo-edit-ref" value={editRefDoc} onChange={(e) => setEditRefDoc(e.target.value)} />
          </Field>
          <Field id="vo-edit-desc" label={t("description")}>
            <Textarea id="vo-edit-desc" value={editDescription} onChange={(e) => setEditDescription(e.target.value)} />
          </Field>
        </div>
      </Drawer>

      <ConfirmDialog
        open={approveOpen}
        onOpenChange={setApproveOpen}
        title={t("variationApproveTitle")}
        confirmLabel={t("variationApprove")}
        cancelLabel={tCommon("cancel")}
        loading={approveMutation.isPending}
        onConfirm={() => approveMutation.mutate(v.rowVersion)}
      >
        <div className="space-y-3">
          <Field id="vo-approved-amount" label={t("approvedAmount")}>
            <Input
              id="vo-approved-amount"
              type="number"
              value={approvedAmount}
              onChange={(e) => setApprovedAmount(e.target.value)}
            />
          </Field>
          <Field id="vo-approve-reason" label={t("decisionReason")}>
            <Textarea
              id="vo-approve-reason"
              value={approveReason}
              onChange={(e) => setApproveReason(e.target.value)}
            />
          </Field>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={rejectOpen}
        onOpenChange={setRejectOpen}
        title={t("variationRejectTitle")}
        confirmLabel={t("variationReject")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={rejectMutation.isPending}
        disabled={!rejectReason.trim()}
        onConfirm={() => rejectMutation.mutate(v.rowVersion)}
      >
        <Field id="vo-reject-reason" label={t("decisionReason")} required>
          <Textarea
            id="vo-reject-reason"
            value={rejectReason}
            onChange={(e) => setRejectReason(e.target.value)}
          />
        </Field>
      </ConfirmDialog>
    </>
  );
}
