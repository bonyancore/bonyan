"use client";

import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { AlertTriangle, FileText } from "lucide-react";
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
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  signContractAmendment,
  startContractAmendment,
  updateContractVersion,
  type ContractVersion,
} from "../api";
import { contractKeys } from "../keys";
import { useContract, useContractVersions } from "../queries";

export function ContractVersions({ id }: { id: string }) {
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
  const contractQuery = useContract(id);
  const versionsQuery = useContractVersions(id);

  const canAmend = can(PERMISSIONS.CONTRACTS_CONTRACT_AMEND);
  const canSign = can(PERMISSIONS.CONTRACTS_CONTRACT_SIGN);
  const canUpdate = can(PERMISSIONS.CONTRACTS_CONTRACT_UPDATE);

  const [actionError, setActionError] = useState<string | null>(null);
  const [amendOpen, setAmendOpen] = useState(false);
  const [changeReason, setChangeReason] = useState("");

  const [editingVersion, setEditingVersion] = useState<ContractVersion | null>(null);
  const [vValue, setVValue] = useState("");
  const [vStart, setVStart] = useState("");
  const [vCompletion, setVCompletion] = useState("");
  const [vTermsDays, setVTermsDays] = useState("30");
  const [vDlpMonths, setVDlpMonths] = useState("12");
  const [vAdvancePct, setVAdvancePct] = useState("0");
  const [vAdvanceRecPct, setVAdvanceRecPct] = useState("0");
  const [vRetentionPct, setVRetentionPct] = useState("0");
  const [vRetentionCapPct, setVRetentionCapPct] = useState("");
  const [vVatRatePct, setVVatRatePct] = useState("0");

  const [signingVersion, setSigningVersion] = useState<ContractVersion | null>(null);
  const [signedDate, setSignedDate] = useState(new Date().toISOString().slice(0, 10));

  const invalidate = () => {
    void qc.invalidateQueries({ queryKey: contractKeys.detail(tenantId, id) });
    void qc.invalidateQueries({ queryKey: [...contractKeys.detail(tenantId, id), "versions"] });
    void versionsQuery.refetch();
  };

  const amendMutation = useMutation({
    mutationFn: (fromVersionId?: string | null) =>
      startContractAmendment(id, {
        changeReason: changeReason.trim(),
        fromVersionId: fromVersionId ?? null,
      }),
    onSuccess: () => {
      setAmendOpen(false);
      setChangeReason("");
      setActionError(null);
      invalidate();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const updateVersionMutation = useMutation({
    mutationFn: (version: ContractVersion) =>
      updateContractVersion(
        id,
        version.id,
        {
          contractValue: Number(vValue || version.contractValue || 0),
          startDate: vStart || version.startDate,
          completionDate: vCompletion || version.completionDate,
          defectsLiabilityMonths: Number(vDlpMonths || version.defectsLiabilityMonths),
          paymentTermsDays: Number(vTermsDays || version.paymentTermsDays),
          applicationCycleDay: version.applicationCycleDay,
          advancePct: Number(vAdvancePct || version.advancePct || 0),
          advanceRecoveryPct: Number(vAdvanceRecPct || version.advanceRecoveryPct || 0),
          retentionPct: Number(vRetentionPct || version.retentionPct || 0),
          retentionCapPct: vRetentionCapPct.trim() ? Number(vRetentionCapPct) : null,
          vatTaxCodeId: version.vatTaxCodeId,
          vatRatePct: Number(vVatRatePct || version.vatRatePct || 0),
          certificateRoundingScale: version.certificateRoundingScale,
          latePenaltyPctPerWeek: version.latePenaltyPctPerWeek,
          latePenaltyCapPct: version.latePenaltyCapPct,
          voCumulativeAlertPct: version.voCumulativeAlertPct ?? 0,
          termsJson: version.termsJson,
        },
        String(version.rowVersion),
      ),
    onSuccess: () => {
      setEditingVersion(null);
      setActionError(null);
      invalidate();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const signVersionMutation = useMutation({
    mutationFn: (version: ContractVersion) =>
      signContractAmendment(id, version.id, { signedDate }),
    onSuccess: () => {
      setSigningVersion(null);
      setActionError(null);
      invalidate();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const openEditVersion = (version: ContractVersion) => {
    setEditingVersion(version);
    setVValue(version.contractValue != null ? String(version.contractValue) : "");
    setVStart(version.startDate?.slice(0, 10) ?? "");
    setVCompletion(version.completionDate?.slice(0, 10) ?? "");
    setVTermsDays(String(version.paymentTermsDays ?? 30));
    setVDlpMonths(String(version.defectsLiabilityMonths ?? 12));
    setVAdvancePct(String(version.advancePct ?? 0));
    setVAdvanceRecPct(String(version.advanceRecoveryPct ?? 0));
    setVRetentionPct(String(version.retentionPct ?? 0));
    setVRetentionCapPct(version.retentionCapPct != null ? String(version.retentionCapPct) : "");
    setVVatRatePct(String(version.vatRatePct ?? 0));
  };

  if (contractQuery.isLoading || versionsQuery.isLoading) {
    return <Card className="h-40 animate-pulse" />;
  }
  if (contractQuery.isError || !contractQuery.data || versionsQuery.isError) {
    return (
      <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
        <div className="flex items-center gap-2 text-ui text-danger-900">
          <AlertTriangle className="h-4 w-4" />
          <span role="alert">{tErrors(resolveErrorKey(versionsQuery.error ?? contractQuery.error))}</span>
        </div>
      </Card>
    );
  }

  const contract = contractQuery.data;
  const versions = versionsQuery.data ?? [];
  const canStartAmendment = canAmend && (contract.status === "signed" || contract.status === "active");

  return (
    <>
      <PageHeader
        title={t("contractVersionsTitle")}
        subtitle={contract.contractNumber}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: t("title"), href: "/contracts" },
          { label: contract.contractNumber, href: `/contracts/${contract.id}` },
          { label: t("contractVersionsTitle") },
        ]}
        actions={
          <div className="flex flex-wrap gap-2">
            {canStartAmendment ? (
              <Button size="sm" onClick={() => { setChangeReason(""); setAmendOpen(true); }}>
                {t("newAmendment")}
              </Button>
            ) : null}
            <Button size="sm" variant="outline" onClick={() => router.push(`/contracts/${contract.id}`)}>
              {t("backToContract")}
            </Button>
          </div>
        }
      />

      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

      {versions.length === 0 ? (
        <EmptyState icon={<FileText className="h-6 w-6" />} title={t("noVersions")} description={t("noVersionsBody")} />
      ) : (
        <Card className="overflow-hidden">
          <div className="overflow-x-auto">
            <table className="w-full min-w-[1100px] border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("version")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("status")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("current")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("contractValue")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("effectiveStart")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("effectiveCompletion")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("changeReason")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("signedBy")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("signedAt")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("baseline")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("actions")}</th>
                </tr>
              </thead>
              <tbody>
                {versions.map((version) => {
                  const isDraft = version.status.toLowerCase() === "draft";
                  return (
                    <tr key={version.id} className="border-b border-border last:border-0">
                      <td className="px-4 py-3 font-medium text-foreground">v{version.version}</td>
                      <td className="px-4 py-3 text-muted-foreground">{version.status}</td>
                      <td className="px-4 py-3 text-muted-foreground">{version.isCurrent ? t("current") : "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{version.contractValue !== null ? formatCurrency(version.contractValue, contract.currency, { locale, numerals }) : "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{formatDateValue(version.startDate, { locale, numerals, dateStyle: "short" })}</td>
                      <td className="px-4 py-3 text-muted-foreground">{formatDateValue(version.completionDate, { locale, numerals, dateStyle: "short" })}</td>
                      <td className="px-4 py-3 text-muted-foreground">{version.changeReason ?? "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{version.signedBy ?? "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{version.signedAt ? formatDateValue(version.signedAt, { locale, numerals, dateStyle: "short" }) : "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{version.isCurrent ? t("currentBaseline") : t("historical")}</td>
                      <td className="px-4 py-3">
                        <div className="flex flex-wrap gap-2">
                          {isDraft && (canUpdate || canAmend) ? (
                            <Button size="sm" variant="outline" onClick={() => openEditVersion(version)}>
                              {t("editVersion")}
                            </Button>
                          ) : null}
                          {isDraft && canSign ? (
                            <Button size="sm" onClick={() => { setSignedDate(new Date().toISOString().slice(0, 10)); setSigningVersion(version); }}>
                              {t("signVersion")}
                            </Button>
                          ) : null}
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </Card>
      )}

      <ConfirmDialog
        open={amendOpen}
        onOpenChange={setAmendOpen}
        title={t("newAmendmentTitle")}
        confirmLabel={t("newAmendment")}
        cancelLabel={tCommon("cancel")}
        loading={amendMutation.isPending}
        disabled={!changeReason.trim()}
        onConfirm={() => amendMutation.mutate(contract.currentVersionId)}
      >
        <Field id="amend-reason" label={t("changeReason")} required>
          <Textarea id="amend-reason" value={changeReason} onChange={(e) => setChangeReason(e.target.value)} />
        </Field>
      </ConfirmDialog>

      <Drawer
        open={Boolean(editingVersion)}
        onOpenChange={(open) => !open && setEditingVersion(null)}
        title={t("editVersionTitle")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={() => setEditingVersion(null)}>
              {tCommon("cancel")}
            </Button>
            <Button
              disabled={updateVersionMutation.isPending}
              onClick={() => editingVersion && updateVersionMutation.mutate(editingVersion)}
            >
              {t("saveChanges")}
            </Button>
          </div>
        }
      >
        <div className="space-y-3">
          <Field id="ver-value" label={t("contractValue")}>
            <Input id="ver-value" type="number" className="num" value={vValue} onChange={(e) => setVValue(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="ver-start" label={t("effectiveStart")}>
              <Input id="ver-start" type="date" value={vStart} onChange={(e) => setVStart(e.target.value)} />
            </Field>
            <Field id="ver-completion" label={t("effectiveCompletion")}>
              <Input id="ver-completion" type="date" value={vCompletion} onChange={(e) => setVCompletion(e.target.value)} />
            </Field>
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="ver-terms" label={t("paymentTermsDays")}>
              <Input id="ver-terms" type="number" className="num" value={vTermsDays} onChange={(e) => setVTermsDays(e.target.value)} />
            </Field>
            <Field id="ver-dlp" label={t("defectsLiabilityMonths")}>
              <Input id="ver-dlp" type="number" className="num" value={vDlpMonths} onChange={(e) => setVDlpMonths(e.target.value)} />
            </Field>
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="ver-adv" label={t("advancePct")}>
              <Input id="ver-adv" type="number" className="num" value={vAdvancePct} onChange={(e) => setVAdvancePct(e.target.value)} />
            </Field>
            <Field id="ver-adv-rec" label={t("advanceRecoveryPct")}>
              <Input id="ver-adv-rec" type="number" className="num" value={vAdvanceRecPct} onChange={(e) => setVAdvanceRecPct(e.target.value)} />
            </Field>
          </div>
          <div className="grid gap-3 sm:grid-cols-3">
            <Field id="ver-ret" label={t("retentionPct")}>
              <Input id="ver-ret" type="number" className="num" value={vRetentionPct} onChange={(e) => setVRetentionPct(e.target.value)} />
            </Field>
            <Field id="ver-ret-cap" label={t("retentionCapPct")}>
              <Input id="ver-ret-cap" type="number" className="num" value={vRetentionCapPct} onChange={(e) => setVRetentionCapPct(e.target.value)} />
            </Field>
            <Field id="ver-vat" label={t("vatRatePct")}>
              <Input id="ver-vat" type="number" className="num" value={vVatRatePct} onChange={(e) => setVVatRatePct(e.target.value)} />
            </Field>
          </div>
        </div>
      </Drawer>

      <ConfirmDialog
        open={Boolean(signingVersion)}
        onOpenChange={(open) => !open && setSigningVersion(null)}
        title={t("signVersionTitle")}
        confirmLabel={t("signVersion")}
        cancelLabel={tCommon("cancel")}
        loading={signVersionMutation.isPending}
        disabled={!signedDate}
        onConfirm={() => signingVersion && signVersionMutation.mutate(signingVersion)}
      >
        <Field id="ver-signed-date" label={t("signedDate")} required>
          <Input id="ver-signed-date" type="date" value={signedDate} onChange={(e) => setSignedDate(e.target.value)} />
        </Field>
      </ConfirmDialog>
    </>
  );
}