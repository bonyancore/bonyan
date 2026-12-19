"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter, useSearchParams } from "next/navigation";
import { AlertTriangle, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { useActiveProject } from "@/features/projects/active-project";
import { formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { useContracts, useMeasurementSheets, useCreatePaymentApplication } from "../queries";

const DEDUCTION_TYPES = [
  "penalty",
  "client_supplied_material",
  "insurance",
  "stamp_duty",
  "withholding",
  "back_charge_client",
  "other",
] as const;

type DeductionRow = {
  key: string;
  deductionType: string;
  description: string;
  amount: string;
};

const ELIGIBLE_CONTRACT_STATUSES = new Set(["signed", "active"]);

export function PaymentApplicationCreate() {
  const t = useTranslations("contracts");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user, can } = useAuth();
  const numerals = user?.numerals ?? null;
  const router = useRouter();
  const searchParams = useSearchParams();
  const { activeProjectId } = useActiveProject();
  const [contractId, setContractId] = useState(searchParams.get("contractId") ?? "");
  const [sheetId, setSheetId] = useState("");
  const [deductions, setDeductions] = useState<DeductionRow[]>([]);
  const [rowSeq, setRowSeq] = useState(0);
  const [skipSequence, setSkipSequence] = useState(false);
  const [skipReason, setSkipReason] = useState("");
  const [localError, setLocalError] = useState<string | null>(null);

  const contractsQuery = useContracts(activeProjectId ?? undefined);
  const sheetsQuery = useMeasurementSheets(contractId || undefined);
  const createMutation = useCreatePaymentApplication();

  const eligibleContracts = (contractsQuery.data ?? []).filter((contract) =>
    ELIGIBLE_CONTRACT_STATUSES.has(contract.status),
  );
  const verifiedSheets = (sheetsQuery.data ?? []).filter(
    (sheet) => sheet.status === "verified" && !sheet.lockedByApplicationId,
  );
  const canSkipSequence = can(PERMISSIONS.CONTRACTS_PAYMENT_APPLICATION_SKIP_SEQUENCE);

  const updateRow = (key: string, patch: Partial<DeductionRow>) => {
    setDeductions((rows) => rows.map((row) => (row.key === key ? { ...row, ...patch } : row)));
  };

  const addRow = () => {
    setRowSeq((n) => n + 1);
    setDeductions((rows) => [
      ...rows,
      { key: `new-${rowSeq}`, deductionType: "penalty", description: "", amount: "" },
    ]);
  };

  const submit = () => {
    setLocalError(null);
    if (!contractId || !sheetId) {
      setLocalError(t("selectContractAndSheet"));
      return;
    }
    for (const row of deductions) {
      if (!row.description.trim() || !(Number(row.amount) > 0)) {
        setLocalError(t("invalidDeductionRow"));
        return;
      }
    }
    if (skipSequence && canSkipSequence && !skipReason.trim()) {
      setLocalError(t("skipSequenceReasonRequired"));
      return;
    }
    createMutation.mutate(
      {
        contractId,
        body: {
          measurementSheetId: sheetId,
          skipSequence: skipSequence && canSkipSequence,
          skipSequenceReason: skipSequence && canSkipSequence ? skipReason.trim() : null,
          deductions: deductions.map((row) => ({
            deductionType: row.deductionType,
            description: row.description.trim(),
            amount: Number(row.amount),
          })),
        },
      },
      { onSuccess: (created) => router.push(`/contracts/payment-applications/${created.id}`) },
    );
  };

  const error = localError ? localError : createMutation.error ? tErrors(resolveErrorKey(createMutation.error)) : null;

  return (
    <>
      <PageHeader
        title={t("newPaymentApplication")}
        subtitle={t("newPaymentApplicationSubtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: t("title"), href: "/contracts" },
          { label: t("paymentApplicationsTitle"), href: "/contracts/payment-applications" },
          { label: t("newPaymentApplication") },
        ]}
        actions={
          <Button
            size="sm"
            variant="outline"
            onClick={() => router.push("/contracts/payment-applications")}
          >
            {t("backToPaymentApplications")}
          </Button>
        }
      />

      <div className="space-y-4">
        <Card className="space-y-3 p-4">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="payment-app-create-contract">
              {t("contract")}
            </label>
            <select
              id="payment-app-create-contract"
              className="h-9 rounded border px-2"
              value={contractId}
              onChange={(e) => {
                setContractId(e.target.value);
                setSheetId("");
              }}
            >
              <option value="">{t("selectPlaceholder")}</option>
              {eligibleContracts.map((contract) => (
                <option key={contract.id} value={contract.id}>
                  {contract.contractNumber} — {contract.title}
                </option>
              ))}
            </select>
            {!contractsQuery.isLoading && eligibleContracts.length === 0 ? (
              <div className="text-caption text-muted-foreground">{t("noEligibleContracts")}</div>
            ) : null}
          </div>

          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="payment-app-create-sheet">
              {t("selectSheet")}
            </label>
            <select
              id="payment-app-create-sheet"
              className="h-9 rounded border px-2"
              value={sheetId}
              onChange={(e) => setSheetId(e.target.value)}
              disabled={!contractId}
            >
              <option value="">{t("selectPlaceholder")}</option>
              {verifiedSheets.map((sheet) => (
                <option key={sheet.id} value={sheet.id}>
                  {sheet.sheetNumber} · {formatDateValue(sheet.periodStart, { locale, numerals, dateStyle: "short" })} - {formatDateValue(sheet.periodEnd, { locale, numerals, dateStyle: "short" })}
                </option>
              ))}
            </select>
            {contractId && !sheetsQuery.isLoading && verifiedSheets.length === 0 ? (
              <div className="text-caption text-muted-foreground">{t("noVerifiedSheets")}</div>
            ) : null}
          </div>
        </Card>

        <Card className="space-y-3 p-4">
          <div className="text-ui font-medium">{t("deductions")}</div>
          <div className="text-caption text-muted-foreground">{t("deductionsEditorNote")}</div>
          {deductions.map((row) => (
            <div key={row.key} className="grid gap-2 md:grid-cols-[180px_1fr_140px_auto]">
              <select
                aria-label={t("deductionType")}
                className="h-9 rounded border px-2"
                value={row.deductionType}
                onChange={(e) => updateRow(row.key, { deductionType: e.target.value })}
              >
                {DEDUCTION_TYPES.map((type) => (
                  <option key={type} value={type}>
                    {t(`deductionTypes.${type}`)}
                  </option>
                ))}
              </select>
              <input
                aria-label={t("description")}
                className="h-9 rounded border px-2"
                value={row.description}
                onChange={(e) => updateRow(row.key, { description: e.target.value })}
              />
              <input
                aria-label={t("deductionAmount")}
                type="number"
                className="h-9 rounded border px-2"
                value={row.amount}
                onChange={(e) => updateRow(row.key, { amount: e.target.value })}
              />
              <Button
                size="sm"
                variant="outline"
                onClick={() => setDeductions((rows) => rows.filter((item) => item.key !== row.key))}
              >
                {t("remove")}
              </Button>
            </div>
          ))}
          <Button size="sm" variant="outline" onClick={addRow}>
            <Plus className="h-4 w-4" />
            {t("addDeduction")}
          </Button>
        </Card>

        {canSkipSequence ? (
          <Card className="space-y-3 p-4">
            <div className="flex items-center gap-2">
              <input
                id="payment-app-create-skip"
                type="checkbox"
                checked={skipSequence}
                onChange={(e) => setSkipSequence(e.target.checked)}
              />
              <label className="text-ui" htmlFor="payment-app-create-skip">
                {t("skipSequence")}
              </label>
            </div>
            {skipSequence ? (
              <div className="flex flex-col gap-1">
                <label className="text-caption text-muted-foreground" htmlFor="payment-app-create-skip-reason">
                  {t("skipSequenceReason")}
                </label>
                <input
                  id="payment-app-create-skip-reason"
                  className="h-9 rounded border px-2"
                  value={skipReason}
                  onChange={(e) => setSkipReason(e.target.value)}
                />
              </div>
            ) : null}
          </Card>
        ) : null}

        {error ? (
          <Card className="flex items-center gap-2 border-s-4 border-danger-700 p-4 text-ui text-danger-900">
            <AlertTriangle className="h-4 w-4" />
            <span role="alert">{error}</span>
          </Card>
        ) : null}

        <div>
          <Button size="sm" onClick={submit} disabled={!contractId || !sheetId || createMutation.isPending}>
            {t("createDraft")}
          </Button>
        </div>
      </div>
    </>
  );
}
