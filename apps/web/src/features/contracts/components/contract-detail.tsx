"use client";

import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { AlertTriangle, FileText } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Drawer } from "@/components/ui/drawer";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { updateContractHeader } from "../api";
import { contractKeys } from "../keys";
import { useContract, useContractVersions, useContractAction } from "../queries";
import { RevenueJourney } from "./revenue-journey";

export function ContractDetail({ id }: { id: string }) {
  const t = useTranslations("contracts");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user, can } = useAuth();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;
  const router = useRouter();
  const qc = useQueryClient();
  const query = useContract(id);
  const versionsQuery = useContractVersions(id);
  const actionMutation = useContractAction();
  const [reason, setReason] = useState("");
  const [editOpen, setEditOpen] = useState(false);
  const [editTitle, setEditTitle] = useState("");
  const [editExternalRef, setEditExternalRef] = useState("");
  const [editError, setEditError] = useState<string | null>(null);

  const editHeaderMutation = useMutation({
    mutationFn: (rowVersion: number) =>
      updateContractHeader(
        id,
        {
          title: editTitle.trim(),
          externalRef: editExternalRef.trim() || null,
        },
        String(rowVersion),
      ),
    onSuccess: () => {
      setEditOpen(false);
      setEditError(null);
      void qc.invalidateQueries({ queryKey: contractKeys.detail(tenantId, id) });
    },
    onError: (err) => setEditError(tErrors(resolveErrorKey(err))),
  });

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

  const contract = query.data;
  const currentVersion = contract.currentVersion;

  const runAction = (action: string, payload?: unknown) => {
    actionMutation.mutate({ id: contract.id, action, payload });
  };

  return (
    <>
      <PageHeader
        title={contract.contractNumber}
        subtitle={contract.title}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: t("title"), href: "/contracts" },
          { label: contract.contractNumber },
        ]}
        actions={
          <div className="flex flex-wrap gap-2">
            {can(PERMISSIONS.CONTRACTS_CONTRACT_UPDATE) && contract.status === "draft" ? (
              <Button
                size="sm"
                variant="outline"
                onClick={() => {
                  setEditTitle(contract.title);
                  setEditExternalRef(contract.externalRef ?? "");
                  setEditError(null);
                  setEditOpen(true);
                }}
              >
                {t("editContract")}
              </Button>
            ) : null}
            {can(PERMISSIONS.CONTRACTS_CONTRACT_SIGN) && contract.status === "draft" ? (
              <Button size="sm" onClick={() => runAction("sign", { signedDate: new Date().toISOString().slice(0, 10) })}>
                {t("sign")}
              </Button>
            ) : null}
            {can(PERMISSIONS.CONTRACTS_CONTRACT_UPDATE) && contract.status === "signed" ? (
              <Button size="sm" onClick={() => runAction("start")}>{t("start")}</Button>
            ) : null}
            {can(PERMISSIONS.CONTRACTS_CONTRACT_UPDATE) && contract.status === "active" ? (
              <Button size="sm" variant="outline" onClick={() => runAction("suspend", { reason: reason || null })}>{t("suspend")}</Button>
            ) : null}
            {can(PERMISSIONS.CONTRACTS_CONTRACT_UPDATE) && contract.status === "suspended" ? (
              <Button size="sm" onClick={() => runAction("resume")}>{t("resume")}</Button>
            ) : null}
            {can(PERMISSIONS.CONTRACTS_CONTRACT_UPDATE) && contract.status === "active" ? (
              <Button size="sm" variant="outline" onClick={() => runAction("complete")}>{t("complete")}</Button>
            ) : null}
            {can(PERMISSIONS.CONTRACTS_CONTRACT_UPDATE) && (contract.status === "completed" || contract.status === "terminated") ? (
              <Button size="sm" variant="outline" onClick={() => runAction("close")}>{t("close")}</Button>
            ) : null}
            {can(PERMISSIONS.CONTRACTS_CONTRACT_TERMINATE) && (contract.status === "active" || contract.status === "suspended") ? (
              <Button size="sm" variant="danger" onClick={() => runAction("terminate", { reason: reason || "Terminated" })}>{t("terminate")}</Button>
            ) : null}
          </div>
        }
      />

      <div className="grid gap-4 md:grid-cols-2">
        <Card className="p-4 space-y-2">
          <div className="text-caption text-muted-foreground">{t("status")}</div>
          <div className="text-ui font-medium">{contract.status}</div>
          <div className="text-caption text-muted-foreground">{t("currency")}</div>
          <div className="text-ui">{contract.currency}</div>
          <div className="text-caption text-muted-foreground">{t("contractValue")}</div>
          <div className="text-ui">{contract.currentContractValue !== null ? formatCurrency(contract.currentContractValue, contract.currency, { locale, numerals }) : "—"}</div>
          <div className="text-caption text-muted-foreground">{t("originalContractValue")}</div>
          <div className="text-ui">{contract.originalContractValue !== null ? formatCurrency(contract.originalContractValue, contract.currency, { locale, numerals }) : "—"}</div>
          <div className="text-caption text-muted-foreground">{t("signedDate")}</div>
          <div className="text-ui">{contract.signedDate ? formatDateValue(contract.signedDate, { locale, numerals, dateStyle: "short" }) : "—"}</div>
          <div className="text-caption text-muted-foreground">{t("closedDate")}</div>
          <div className="text-ui">{contract.closedDate ? formatDateValue(contract.closedDate, { locale, numerals, dateStyle: "short" }) : "—"}</div>
          <div className="text-caption text-muted-foreground">{t("externalRef")}</div>
          <div className="text-ui">{contract.externalRef ?? "—"}</div>
          <div className="text-caption text-muted-foreground">{t("clientParty")}</div>
          <div className="text-ui">{contract.clientPartyId}</div>
          <div className="text-caption text-muted-foreground">{t("project")}</div>
          <div className="text-ui">{contract.projectId}</div>
          <div className="text-caption text-muted-foreground">{t("currentVersion")}</div>
          <div className="text-ui">{contract.currentVersionId ?? "—"}</div>
        </Card>

        <Card className="p-4 space-y-2">
          <div className="text-ui font-medium">{t("versions")}</div>
          {(versionsQuery.data ?? []).length === 0 ? (
            <EmptyState icon={<FileText className="h-6 w-6" />} title={t("noVersions")} description={t("noVersionsBody")} />
          ) : (
            <ul className="space-y-2">
              {(versionsQuery.data ?? []).map((version) => (
                <li key={version.id} className="rounded border p-2 text-ui">
                  <div className="font-medium">v{version.version} {version.isCurrent ? t("current") : ""}</div>
                  <div className="text-caption text-muted-foreground">{version.status}</div>
                  <div className="text-caption text-muted-foreground">{version.contractValue !== null ? formatCurrency(version.contractValue, contract.currency, { locale, numerals }) : "—"}</div>
                  <div className="text-caption text-muted-foreground">{t("paymentTermsDays")}: {version.paymentTermsDays}</div>
                  <div className="text-caption text-muted-foreground">{t("retentionPct")}: {version.retentionPct ?? "—"}</div>
                  <div className="text-caption text-muted-foreground">{t("advancePct")}: {version.advancePct ?? "—"}</div>
                  {version.retentionReleaseRules && version.retentionReleaseRules.length > 0 ? (
                    <div className="text-caption text-muted-foreground">{t("retentionReleaseRules")}: {version.retentionReleaseRules.length}</div>
                  ) : null}
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>

      {currentVersion ? (
        <Card className="p-4 space-y-2">
          <div className="text-ui font-medium">{t("paymentTerms")}</div>
          <div className="text-caption text-muted-foreground">{t("paymentTermsDays")}: {currentVersion.paymentTermsDays}</div>
          <div className="text-caption text-muted-foreground">{t("applicationCycleDay")}: {currentVersion.applicationCycleDay ?? "—"}</div>
          <div className="text-caption text-muted-foreground">{t("advancePct")}: {currentVersion.advancePct ?? "—"}</div>
          <div className="text-caption text-muted-foreground">{t("advanceRecoveryPct")}: {currentVersion.advanceRecoveryPct ?? "—"}</div>
          <div className="text-caption text-muted-foreground">{t("retentionPct")}: {currentVersion.retentionPct ?? "—"}</div>
          <div className="text-caption text-muted-foreground">{t("retentionCapPct")}: {currentVersion.retentionCapPct ?? "—"}</div>
        </Card>
      ) : null}

      <RevenueJourney contractId={contract.id} />

      <Card className="p-4 space-y-3">
        <div className="flex items-center justify-between">
          <div className="text-ui font-medium">{t("contractVersionsTitle")}</div>
          <Button size="sm" variant="outline" onClick={() => router.push(`/contracts/${contract.id}/versions`)}>{t("openVersions")}</Button>
        </div>
        <div className="flex items-center justify-between">
          <div className="text-ui font-medium">{t("linkedBoq")}</div>
          <Button size="sm" variant="outline" onClick={() => router.push(`/contracts/${contract.id}/boq`)}>{t("openBoq")}</Button>
        </div>
        <div className="flex items-center justify-between">
          <div className="text-ui font-medium">{t("measurementSheets")}</div>
          <Button size="sm" variant="outline" onClick={() => router.push(`/contracts/${contract.id}/measurements`)}>{t("openMeasurementSheets")}</Button>
        </div>
        {can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_VIEW) ? (
          <div className="flex items-center justify-between">
            <div className="text-ui font-medium">{t("relatedPaymentApplications")}</div>
            <Button size="sm" variant="outline" onClick={() => router.push(`/contracts/payment-applications?contractId=${contract.id}`)}>{t("openPaymentApplications")}</Button>
          </div>
        ) : null}
        {can(PERMISSIONS.CONTRACTS_VARIATION_VIEW) ? (
          <div className="flex items-center justify-between">
            <div className="text-ui font-medium">{t("variationsTitle")}</div>
            <Button size="sm" variant="outline" onClick={() => router.push(`/contracts/${contract.id}/variations`)}>{t("openVariations")}</Button>
          </div>
        ) : null}
        {can(PERMISSIONS.CONTRACTS_RETENTION_VIEW) ? (
          <div className="flex items-center justify-between">
            <div className="text-ui font-medium">{t("retentionTitle")}</div>
            <Button size="sm" variant="outline" onClick={() => router.push(`/contracts/${contract.id}/retention`)}>{t("openRetention")}</Button>
          </div>
        ) : null}
      </Card>

      {can(PERMISSIONS.CONTRACTS_CONTRACT_TERMINATE) ? (
        <Card className="p-4 space-y-2">
          <div className="text-caption text-muted-foreground">{t("actionReason")}</div>
          <input className="h-9 w-full rounded border px-2" value={reason} onChange={(e) => setReason(e.target.value)} placeholder={t("actionReasonPlaceholder")} />
        </Card>
      ) : null}

      <Drawer
        open={editOpen}
        onOpenChange={setEditOpen}
        title={t("editContractTitle")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={() => setEditOpen(false)}>
              {tCommon("cancel")}
            </Button>
            <Button
              disabled={editHeaderMutation.isPending || !editTitle.trim()}
              onClick={() => editHeaderMutation.mutate(contract.rowVersion)}
            >
              {t("saveChanges")}
            </Button>
          </div>
        }
      >
        <div className="space-y-3">
          {editError ? <InfoBanner tone="danger">{editError}</InfoBanner> : null}
          <Field id="contract-edit-title" label={t("titleField")} required>
            <Input
              id="contract-edit-title"
              value={editTitle}
              onChange={(e) => setEditTitle(e.target.value)}
            />
          </Field>
          <Field id="contract-edit-ref" label={t("externalRef")}>
            <Input
              id="contract-edit-ref"
              value={editExternalRef}
              onChange={(e) => setEditExternalRef(e.target.value)}
            />
          </Field>
        </div>
      </Drawer>
    </>
  );
}