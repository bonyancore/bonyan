"use client";

import { useState, type FormEvent } from "react";
import * as Dialog from "@radix-ui/react-dialog";
import { X } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { DataTable, type DataTableColumn } from "@/components/ui/data-table";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Switch } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { resolveErrorKey } from "@/lib/api/errors";
import type { PlanDto } from "./api";
import { useCreatePlan, useOperatorSession, usePlans } from "./queries";
import { OperatorRetryButton } from "./retry-button";

export function PlansConsole() {
  const t = useTranslations("operator");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();

  const { data: session } = useOperatorSession();
  const operatorId = session?.operatorId ?? "";
  const canManageCatalog = Boolean(
    session?.permissions.includes("operator.catalog.manage") ||
      session?.roles.includes("super_admin"),
  );

  const { data: plans = [], isLoading, isError, error: loadError, refetch } = usePlans(operatorId);
  const createPlan = useCreatePlan(operatorId);

  const [createOpen, setCreateOpen] = useState(false);
  const [code, setCode] = useState("");
  const [nameAr, setNameAr] = useState("");
  const [nameEn, setNameEn] = useState("");
  const [tierRank, setTierRank] = useState("1");
  const [available, setAvailable] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const handleCreate = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setError(null);
    try {
      await createPlan.mutateAsync({
        code: code.trim(),
        nameAr: nameAr.trim(),
        nameEn: nameEn.trim() || nameAr.trim(),
        tierRank: Number(tierRank) || 1,
        isAvailableForNewSubscriptions: available,
        modules: [],
      });
      setCreateOpen(false);
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    }
  };

  const columns: DataTableColumn<PlanDto>[] = [
    {
      key: "name",
      header: t("colPlan"),
      render: (p) => (
        <div>
          <div className="font-semibold text-foreground">
            {locale === "ar" ? p.nameAr : p.nameEn}
          </div>
          <div className="num font-mono text-caption text-muted-foreground">{p.code}</div>
        </div>
      ),
    },
    {
      key: "tier",
      header: t("tierRankLabel"),
      render: (p) => <span className="num">{p.tierRank}</span>,
    },
    {
      key: "modules",
      header: t("colModule"),
      render: (p) => (
        <div className="flex flex-wrap gap-1">
          {p.modules
            .filter((m) => m.included)
            .map((m) => (
              <StatusChip key={m.moduleCode} tone="neutral">
                {m.moduleCode}
              </StatusChip>
            ))}
        </div>
      ),
    },
  ];

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="num font-mono text-caption text-muted-foreground">
          {t("consoleTitle")} / {t("navPlans")}
        </div>
        <PageHeader
          title={t("plansTitle")}
          subtitle={t("plansSubtitle")}
          action={
            canManageCatalog ? (
              <Button
                onClick={() => {
                  createPlan.resetIdempotencyKey();
                  setCreateOpen(true);
                }}
              >
                {t("newPlan")}
              </Button>
            ) : null
          }
        />
      </div>

      {isError ? (
        <InfoBanner
          tone="danger"
          action={<OperatorRetryButton error={loadError} onRetry={() => refetch()} />}
        >
          {tErrors(resolveErrorKey(loadError))}
        </InfoBanner>
      ) : (
        <DataTable
          columns={columns}
          rows={plans}
          getRowKey={(p) => p.code}
          loading={isLoading}
          emptyState={
            <EmptyState
              title={t("emptyPlans")}
              action={
                canManageCatalog ? (
                  <Button
                    onClick={() => {
                      createPlan.resetIdempotencyKey();
                      setCreateOpen(true);
                    }}
                  >
                    {t("newPlan")}
                  </Button>
                ) : null
              }
            />
          }
        />
      )}

      <Dialog.Root open={createOpen} onOpenChange={setCreateOpen}>
        <Dialog.Portal>
          <Dialog.Overlay className="fixed inset-0 z-50 bg-ink-950/40 backdrop-blur-[1px]" />
          <Dialog.Content className="fixed start-1/2 top-1/2 z-50 w-[calc(100%-2rem)] max-w-md -translate-x-1/2 -translate-y-1/2 rounded-lg bg-card p-6 text-card-foreground shadow-lg outline-none rtl:translate-x-1/2">
            <div className="flex items-start justify-between gap-4">
              <Dialog.Title className="text-h2 text-foreground">{t("newPlan")}</Dialog.Title>
              <Dialog.Close
                aria-label={tCommon("cancel")}
                className="rounded-md p-1.5 text-muted-foreground hover:bg-hover hover:text-foreground"
              >
                <X className="size-4" aria-hidden />
              </Dialog.Close>
            </div>
            <form onSubmit={handleCreate} className="mt-4 space-y-4">
              {error ? <InfoBanner tone="danger">{error}</InfoBanner> : null}
              <Field id="plan-code" label={t("codeLabel")} required>
                <Input id="plan-code" value={code} onChange={(e) => setCode(e.target.value)} required />
              </Field>
              <Field id="plan-ar" label={t("nameArLabel")} required>
                <Input id="plan-ar" value={nameAr} onChange={(e) => setNameAr(e.target.value)} required />
              </Field>
              <Field id="plan-en" label={t("nameEnLabel")}>
                <Input id="plan-en" value={nameEn} onChange={(e) => setNameEn(e.target.value)} />
              </Field>
              <Field id="plan-tier" label={t("tierRankLabel")}>
                <Input
                  id="plan-tier"
                  type="number"
                  className="num"
                  value={tierRank}
                  onChange={(e) => setTierRank(e.target.value)}
                />
              </Field>
              <div className="flex items-center justify-between">
                <span className="text-caption">{t("availableLabel")}</span>
                <Switch checked={available} onCheckedChange={setAvailable} label={t("availableLabel")} />
              </div>
              <div className="flex justify-end gap-2">
                <Button variant="outline" onClick={() => setCreateOpen(false)}>
                  {tCommon("cancel")}
                </Button>
                <Button type="submit" disabled={createPlan.isPending}>
                  {tCommon("save")}
                </Button>
              </div>
            </form>
          </Dialog.Content>
        </Dialog.Portal>
      </Dialog.Root>
    </div>
  );
}
