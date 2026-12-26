"use client";

import { useState } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Plus } from "lucide-react";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Drawer } from "@/components/ui/drawer";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue } from "@/lib/format";
import {
  autoMatchBankStatement,
  createBankAccount,
  deactivateBankAccount,
  getBankStatement,
  importBankStatement,
  listBankAccounts,
  listBankStatements,
  manualMatchBankStatementLine,
  type BankStatementLine,
} from "../api";
import { CashNav } from "./cash-nav";

export function BankView() {
  const t = useTranslations("cashPayables");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const tenantId = user?.tenantId;
  const numerals = user?.numerals ?? null;
  const { push } = useToast();
  const canManage = useCan(PERMISSIONS.CASH_PAYABLE_PLAN);

  const [actionError, setActionError] = useState<string | null>(null);
  const [accountOpen, setAccountOpen] = useState(false);
  const [bankName, setBankName] = useState("");
  const [accountName, setAccountName] = useState("");
  const [currency, setCurrency] = useState("SAR");
  const [branch, setBranch] = useState("");
  const [accountNo, setAccountNo] = useState("");
  const [iban, setIban] = useState("");
  const [swift, setSwift] = useState("");
  const [isPrimary, setIsPrimary] = useState(false);

  const [importOpen, setImportOpen] = useState(false);
  const [stmtAccountId, setStmtAccountId] = useState("");
  const [stmtDate, setStmtDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [openingBalance, setOpeningBalance] = useState("0");
  const [closingBalance, setClosingBalance] = useState("0");
  const [csvContent, setCsvContent] = useState("");
  const [selectedStmtId, setSelectedStmtId] = useState<string | null>(null);
  const [matchLine, setMatchLine] = useState<BankStatementLine | null>(null);
  const [matchPayableId, setMatchPayableId] = useState("");
  const [matchReceivableId, setMatchReceivableId] = useState("");

  const accountsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "cash", "bank-accounts"),
    queryFn: ({ signal }) => listBankAccounts(signal),
    enabled: Boolean(tenantId),
  });

  const statementsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "cash", "bank-statements"),
    queryFn: ({ signal }) => listBankStatements(undefined, signal),
    enabled: Boolean(tenantId),
  });

  const statementDetailQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "cash", "bank-statement", selectedStmtId ?? ""),
    queryFn: ({ signal }) => getBankStatement(selectedStmtId!, signal),
    enabled: Boolean(tenantId && selectedStmtId),
  });

  const manualMatchMutation = useMutation({
    mutationFn: () =>
      manualMatchBankStatementLine(selectedStmtId!, matchLine!.id, {
        payableId: matchPayableId.trim() || null,
        receivableId: matchReceivableId.trim() || null,
      }),
    onSuccess: () => {
      setMatchLine(null);
      setMatchPayableId("");
      setMatchReceivableId("");
      setActionError(null);
      push(t("manualMatchedOk"), "ok");
      void statementDetailQuery.refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const createAccountMutation = useMutation({
    mutationFn: () =>
      createBankAccount({
        bankName: bankName.trim(),
        accountName: accountName.trim(),
        currency: currency.trim() || "SAR",
        branch: branch.trim() || null,
        accountNo: accountNo.trim() || null,
        iban: iban.trim() || null,
        swift: swift.trim() || null,
        isPrimary,
      }),
    onSuccess: () => {
      setAccountOpen(false);
      setBankName("");
      setAccountName("");
      setBranch("");
      setAccountNo("");
      setIban("");
      setSwift("");
      setIsPrimary(false);
      setActionError(null);
      void accountsQuery.refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const deactivateMutation = useMutation({
    mutationFn: (id: string) => deactivateBankAccount(id),
    onSuccess: () => {
      setActionError(null);
      void accountsQuery.refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const importMutation = useMutation({
    mutationFn: () =>
      importBankStatement({
        bankAccountId: stmtAccountId,
        statementDate: stmtDate,
        openingBalance: Number(openingBalance) || 0,
        closingBalance: Number(closingBalance) || 0,
        csvContent,
      }),
    onSuccess: () => {
      setImportOpen(false);
      setCsvContent("");
      setActionError(null);
      void statementsQuery.refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const autoMatchMutation = useMutation({
    mutationFn: (id: string) => autoMatchBankStatement(id),
    onSuccess: () => {
      setActionError(null);
      push(t("autoMatchedOk"), "ok");
      void statementsQuery.refetch();
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const accounts = accountsQuery.data ?? [];
  const statements = statementsQuery.data ?? [];

  return (
    <>
      <CashNav />
      <PageHeader title={t("bankTitle")} subtitle={t("bankSubtitle")} />

      <div className="space-y-4">
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

        <Card className="space-y-3 p-5">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <Overline>{t("bankAccounts")}</Overline>
            {canManage ? (
              <Button size="sm" variant="outline" onClick={() => setAccountOpen(true)}>
                <Plus className="size-3.5" aria-hidden />
                {t("addBankAccount")}
              </Button>
            ) : null}
          </div>
          {accountsQuery.isLoading ? (
            <Card className="h-24 animate-pulse" />
          ) : accounts.length === 0 ? (
            <p className="text-caption text-muted-foreground">{t("noBankAccounts")}</p>
          ) : (
            <ul className="divide-y text-ui">
              {accounts.map((acc) => (
                <li key={acc.id} className="flex flex-wrap items-center justify-between gap-2 py-2.5">
                  <div>
                    <span className="font-medium text-foreground">{acc.accountName}</span>
                    <span className="ms-2 text-caption text-muted-foreground">{acc.bankName}</span>
                    {acc.iban ? <span className="ms-2 font-mono text-caption text-muted-foreground">{acc.iban}</span> : null}
                  </div>
                  <div className="flex items-center gap-2">
                    <span className="text-caption text-muted-foreground">{acc.currency}</span>
                    <StatusChip tone={acc.isActive === false ? "neutral" : "ok"}>
                      {acc.isActive === false ? "inactive" : "active"}
                    </StatusChip>
                    {canManage && acc.isActive !== false ? (
                      <Button
                        size="sm"
                        variant="ghost"
                        disabled={deactivateMutation.isPending}
                        onClick={() => deactivateMutation.mutate(acc.id)}
                      >
                        {t("deactivate")}
                      </Button>
                    ) : null}
                  </div>
                </li>
              ))}
            </ul>
          )}
        </Card>

        <Card className="space-y-3 p-5">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <Overline>{t("bankStatements")}</Overline>
            {canManage && accounts.length > 0 ? (
              <Button
                size="sm"
                variant="outline"
                onClick={() => {
                  setStmtAccountId(accounts[0]?.id ?? "");
                  setImportOpen(true);
                }}
              >
                <Plus className="size-3.5" aria-hidden />
                {t("importStatement")}
              </Button>
            ) : null}
          </div>
          {statementsQuery.isLoading ? (
            <Card className="h-24 animate-pulse" />
          ) : statements.length === 0 ? (
            <p className="text-caption text-muted-foreground">{t("noStatements")}</p>
          ) : (
            <ul className="divide-y text-ui">
              {statements.map((stmt) => (
                <li key={stmt.id} className="flex flex-wrap items-center justify-between gap-2 py-2.5">
                  <div>
                    <span className="num font-medium text-foreground">
                      {formatDateValue(stmt.statementDate, { locale, numerals })}
                    </span>
                    <span className="ms-2 num text-caption text-muted-foreground">
                      {formatCurrency(stmt.openingBalance, "SAR", { locale, numerals })} → {formatCurrency(stmt.closingBalance, "SAR", { locale, numerals })}
                    </span>
                  </div>
                  <div className="flex items-center gap-2">
                    {stmt.status ? <StatusChip tone="info">{stmt.status}</StatusChip> : null}
                    <Button
                      size="sm"
                      variant="ghost"
                      onClick={() => setSelectedStmtId((prev) => (prev === stmt.id ? null : stmt.id))}
                    >
                      {t("viewLines")}
                    </Button>
                    {canManage ? (
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={autoMatchMutation.isPending}
                        onClick={() => autoMatchMutation.mutate(stmt.id)}
                      >
                        {t("autoMatch")}
                      </Button>
                    ) : null}
                  </div>
                </li>
              ))}
            </ul>
          )}

          {selectedStmtId && statementDetailQuery.data?.lines ? (
            <div className="space-y-2 border-t border-border pt-3">
              {(statementDetailQuery.data.lines ?? []).map((line) => (
                <div key={line.id} className="flex flex-wrap items-center justify-between gap-2 rounded-md border border-border p-2.5 text-caption">
                  <div>
                    <span className="num font-medium text-foreground">{line.transactionDate ?? "—"}</span>
                    <span className="ms-2 text-muted-foreground">{line.description ?? line.reference ?? "—"}</span>
                  </div>
                  <div className="flex items-center gap-2">
                    <span className="num font-medium">{line.amount != null ? formatCurrency(line.amount, "SAR", { locale, numerals }) : "—"}</span>
                    <StatusChip tone={line.matched ? "ok" : "warn"}>{line.matched ? "matched" : "open"}</StatusChip>
                    {canManage && !line.matched ? (
                      <Button
                        size="sm"
                        variant="outline"
                        onClick={() => {
                          setMatchPayableId("");
                          setMatchReceivableId("");
                          setMatchLine(line);
                        }}
                      >
                        {t("manualMatch")}
                      </Button>
                    ) : null}
                  </div>
                </div>
              ))}
            </div>
          ) : null}
        </Card>
      </div>

      <ConfirmDialog
        open={Boolean(matchLine)}
        onOpenChange={(open) => !open && setMatchLine(null)}
        title={t("manualMatch")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={manualMatchMutation.isPending}
        disabled={!matchPayableId.trim() && !matchReceivableId.trim()}
        onConfirm={() => manualMatchMutation.mutate()}
      >
        <div className="space-y-3">
          <Field id="bm-payable" label={t("payableId")}>
            <Input id="bm-payable" dir="ltr" value={matchPayableId} onChange={(e) => setMatchPayableId(e.target.value)} />
          </Field>
          <Field id="bm-receivable" label={t("receivableId")}>
            <Input id="bm-receivable" dir="ltr" value={matchReceivableId} onChange={(e) => setMatchReceivableId(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>

      <Drawer
        open={accountOpen}
        onOpenChange={setAccountOpen}
        title={t("addBankAccount")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={() => setAccountOpen(false)}>
              {tCommon("cancel")}
            </Button>
            <Button
              disabled={createAccountMutation.isPending || !bankName.trim() || !accountName.trim()}
              onClick={() => createAccountMutation.mutate()}
            >
              {tCommon("save")}
            </Button>
          </div>
        }
      >
        <div className="space-y-3">
          <Field id="ba-bank" label={t("bankName")} required>
            <Input id="ba-bank" value={bankName} onChange={(e) => setBankName(e.target.value)} />
          </Field>
          <Field id="ba-name" label={t("accountName")} required>
            <Input id="ba-name" value={accountName} onChange={(e) => setAccountName(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="ba-currency" label="Currency" required>
              <Input id="ba-currency" dir="ltr" value={currency} onChange={(e) => setCurrency(e.target.value)} />
            </Field>
            <Field id="ba-branch" label={t("branch")}>
              <Input id="ba-branch" value={branch} onChange={(e) => setBranch(e.target.value)} />
            </Field>
          </div>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="ba-no" label={t("accountNo")}>
              <Input id="ba-no" dir="ltr" value={accountNo} onChange={(e) => setAccountNo(e.target.value)} />
            </Field>
            <Field id="ba-swift" label={t("swift")}>
              <Input id="ba-swift" dir="ltr" value={swift} onChange={(e) => setSwift(e.target.value)} />
            </Field>
          </div>
          <Field id="ba-iban" label={t("iban")}>
            <Input id="ba-iban" dir="ltr" value={iban} onChange={(e) => setIban(e.target.value)} />
          </Field>
          <label className="flex items-center gap-2 text-ui">
            <input type="checkbox" checked={isPrimary} onChange={(e) => setIsPrimary(e.target.checked)} />
            {t("isPrimary")}
          </label>
        </div>
      </Drawer>

      <Drawer
        open={importOpen}
        onOpenChange={setImportOpen}
        title={t("importStatement")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={() => setImportOpen(false)}>
              {tCommon("cancel")}
            </Button>
            <Button
              disabled={importMutation.isPending || !stmtAccountId || !stmtDate || !csvContent.trim()}
              onClick={() => importMutation.mutate()}
            >
              {t("importStatement")}
            </Button>
          </div>
        }
      >
        <div className="space-y-3">
          <Field id="stmt-account" label={t("bankAccounts")} required>
            <Select id="stmt-account" value={stmtAccountId} onChange={(e) => setStmtAccountId(e.target.value)}>
              {accounts.map((a) => (
                <option key={a.id} value={a.id}>{a.accountName} — {a.bankName}</option>
              ))}
            </Select>
          </Field>
          <Field id="stmt-date" label={t("statementDate")} required>
            <Input id="stmt-date" type="date" value={stmtDate} onChange={(e) => setStmtDate(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="stmt-open" label={t("openingBalance")}>
              <Input id="stmt-open" type="number" className="num" value={openingBalance} onChange={(e) => setOpeningBalance(e.target.value)} />
            </Field>
            <Field id="stmt-close" label={t("closingBalance")}>
              <Input id="stmt-close" type="number" className="num" value={closingBalance} onChange={(e) => setClosingBalance(e.target.value)} />
            </Field>
          </div>
          <Field id="stmt-csv" label={t("csvContent")} required>
            <Textarea id="stmt-csv" rows={8} value={csvContent} onChange={(e) => setCsvContent(e.target.value)} />
          </Field>
        </div>
      </Drawer>
    </>
  );
}
