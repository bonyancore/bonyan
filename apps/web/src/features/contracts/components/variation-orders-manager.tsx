"use client";

import { useMemo, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Link } from "@/i18n/navigation";
import { AlertTriangle, Inbox, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { useCan } from "@/features/authorization/hooks/use-can";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { createVariation } from "../api";
import { contractKeys } from "../keys";
import { useContract, useContractVariations } from "../queries";

const STATUSES = ["draft", "submitted", "approved", "rejected"] as const;

export function VariationOrdersManager({ contractId }: { contractId: string }) {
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
  const [statusFilter, setStatusFilter] = useState("");
  const [createOpen, setCreateOpen] = useState(false);
  const [voTitle, setVoTitle] = useState("");
  const [voType, setVoType] = useState("addition");
  const [voAmount, setVoAmount] = useState("");
  const [voDays, setVoDays] = useState("");
  const [voDesc, setVoDesc] = useState("");
  const [actionError, setActionError] = useState<string | null>(null);
  const contractQuery = useContract(contractId);
  const query = useContractVariations(contractId, statusFilter || undefined);

  const createMutation = useMutation({
    mutationFn: () =>
      createVariation(contractId, {
        title: voTitle.trim(),
        description: voDesc.trim() || null,
        variationType: voType,
        estimatedAmount: Number(voAmount) || 0,
        timeImpactDays: voDays.trim() ? Number(voDays) : null,
      }),
    onSuccess: () => {
      setCreateOpen(false);
      setVoTitle("");
      setVoType("addition");
      setVoAmount("");
      setVoDays("");
      setVoDesc("");
      setActionError(null);
      void qc.invalidateQueries({ queryKey: contractKeys.variations(tenantId, contractId) });
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const variants = useMemo(() => query.data?.items ?? [], [query.data]);
  const currency = contractQuery.data?.currency ?? variants[0]?.currency ?? "";

  if (!canView) {
    return (
      <>
        <PageHeader title={t("variationsTitle")} subtitle={t("variationsSubtitle")} />
        <InfoBanner tone="danger">{t("variationPermissionDenied")}</InfoBanner>
      </>
    );
  }

  return (
    <>
      <PageHeader
        title={contractQuery.data ? `${t("variationsTitle")} · ${contractQuery.data.contractNumber}` : t("variationsTitle")}
        subtitle={t("variationsSubtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: t("title"), href: "/contracts" },
          { label: contractQuery.data?.contractNumber ?? contractId, href: `/contracts/${contractId}` },
          { label: t("variationsTitle") },
        ]}
        actions={
          canManage ? (
            <Button size="sm" onClick={() => setCreateOpen(true)}>
              <Plus className="size-4" aria-hidden />
              {t("createVariation")}
            </Button>
          ) : null
        }
      />
      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}
      <ConfirmDialog
        open={createOpen}
        onOpenChange={setCreateOpen}
        title={t("createVariationTitle")}
        confirmLabel={t("createVariation")}
        cancelLabel={tCommon("cancel")}
        loading={createMutation.isPending}
        disabled={!voTitle.trim() || !voAmount.trim()}
        onConfirm={() => createMutation.mutate()}
      >
        <div className="space-y-3">
          <Field id="vo-create-title" label={t("titleField")} required>
            <Input id="vo-create-title" value={voTitle} onChange={(e) => setVoTitle(e.target.value)} />
          </Field>
          <div className="grid gap-3 sm:grid-cols-2">
            <Field id="vo-create-type" label={t("variationType")}>
              <select
                id="vo-create-type"
                value={voType}
                onChange={(e) => setVoType(e.target.value)}
                className="h-10 w-full rounded-md border border-input bg-card px-3 text-ui"
              >
                <option value="addition">addition</option>
                <option value="omission">omission</option>
                <option value="modification">modification</option>
              </select>
            </Field>
            <Field id="vo-create-amount" label={t("estimatedAmount")} required>
              <Input
                id="vo-create-amount"
                type="number"
                value={voAmount}
                onChange={(e) => setVoAmount(e.target.value)}
              />
            </Field>
          </div>
          <Field id="vo-create-days" label={t("timeImpactDays")}>
            <Input
              id="vo-create-days"
              type="number"
              value={voDays}
              onChange={(e) => setVoDays(e.target.value)}
            />
          </Field>
          <Field id="vo-create-desc" label={t("description")}>
            <Textarea id="vo-create-desc" value={voDesc} onChange={(e) => setVoDesc(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>
      <div className="space-y-4">
        <div className="flex flex-wrap items-end gap-3">
          <div className="flex flex-col gap-1">
            <label className="text-caption text-muted-foreground" htmlFor="variation-status">
              {t("status")}
            </label>
            <select
              id="variation-status"
              className="h-9 rounded border px-2"
              value={statusFilter}
              onChange={(e) => setStatusFilter(e.target.value)}
            >
              <option value="">{t("allStatuses")}</option>
              {STATUSES.map((status) => (
                <option key={status} value={status}>{status}</option>
              ))}
            </select>
          </div>
          {query.data ? (
            <div className="flex flex-wrap gap-4 text-caption text-muted-foreground">
              <span>
                {t("pendingExposure")}:{" "}
                <span className="num font-medium text-foreground">
                  {query.data.pendingExposureAmount != null
                    ? formatCurrency(query.data.pendingExposureAmount, currency, { locale, numerals })
                    : "—"}
                </span>
              </span>
              <span>
                {t("approvedTotal")}:{" "}
                <span className="num font-medium text-foreground">
                  {query.data.approvedTotalAmount != null
                    ? formatCurrency(query.data.approvedTotalAmount, currency, { locale, numerals })
                    : "—"}
                </span>
              </span>
            </div>
          ) : null}
        </div>

        {query.isLoading ? (
          <div className="space-y-2" role="status">
            {[0, 1, 2].map((i) => <Card key={i} className="h-16 animate-pulse" />)}
          </div>
        ) : query.isError ? (
          <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
            <div className="flex items-center gap-2 text-ui text-danger-900">
              <AlertTriangle className="h-4 w-4" />
              <span role="alert">{tErrors(resolveErrorKey(query.error))}</span>
            </div>
          </Card>
        ) : variants.length === 0 ? (
          <EmptyState icon={<Inbox className="h-6 w-6" />} title={t("noVariations")} description={t("noVariationsBody")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full min-w-[1000px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th className="px-3 py-2 text-start font-medium">{t("variationNumber")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("titleField")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("variationType")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("estimatedAmount")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("approvedAmount")}</th>
                    <th className="px-3 py-2 text-start font-medium">{t("decidedAt")}</th>
                  </tr>
                </thead>
                <tbody>
                  {variants.map((v) => (
                    <tr key={v.id} className="border-b border-border last:border-0 hover:bg-hover">
                      <td className="px-3 py-2">
                        <Link href={`/contracts/variations/${v.id}`} className="font-medium text-primary hover:underline">
                          {v.variationNumber}
                        </Link>
                      </td>
                      <td className="px-3 py-2">{v.title}</td>
                      <td className="px-3 py-2 text-muted-foreground">{v.variationType}</td>
                      <td className="px-3 py-2 text-muted-foreground">{v.status}</td>
                      <td className="num px-3 py-2">
                        {v.estimatedAmount != null ? formatCurrency(v.estimatedAmount, v.currency, { locale, numerals }) : "—"}
                      </td>
                      <td className="num px-3 py-2">
                        {v.approvedAmount != null ? formatCurrency(v.approvedAmount, v.currency, { locale, numerals }) : "—"}
                      </td>
                      <td className="num px-3 py-2 text-muted-foreground">
                        {v.decidedAt ? formatDateValue(v.decidedAt, { locale, numerals, dateStyle: "short" }) : "—"}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        )}
      </div>
    </>
  );
}
