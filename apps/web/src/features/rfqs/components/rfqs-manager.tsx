"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Link, useRouter } from "@/i18n/navigation";
import { AlertTriangle, FileSpreadsheet, Inbox, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Input, Select } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatDateValue } from "@/lib/format";
import type { RfqDetails } from "../api";
import {
  RFQ_STATUSES,
  currentQuotes,
  rfqStatusLabelKey,
  rfqStatusTone,
} from "../model";
import { useRfqs } from "../queries";

export function RfqsManager() {
  const t = useTranslations("rfqs");
  const tCommon = useTranslations("common");
  const nav = useTranslations("nav");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const router = useRouter();
  const { can, user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();

  const canCreate = can(PERMISSIONS.PROCUREMENT_RFQ_CREATE);

  const [statusFilter, setStatusFilter] = useState<string>("");
  const [search, setSearch] = useState("");

  const query = useRfqs(activeProjectId ?? undefined, {
    status: statusFilter || undefined,
    pageSize: 50,
  });

  const items = useMemo(() => {
    const raw = query.data?.items ?? [];
    const term = search.trim().toLowerCase();
    if (!term) return raw;
    return raw.filter(
      (rfq) =>
        rfq.rfqNumber.toLowerCase().includes(term) ||
        rfq.title.toLowerCase().includes(term),
    );
  }, [query.data, search]);

  const counts = useMemo(() => {
    const all = query.data?.items ?? [];
    return {
      total: query.data?.totalCount ?? all.length,
      draft: all.filter((r) => r.status === "draft").length,
      sent: all.filter((r) => r.status === "sent").length,
      awarded: all.filter((r) => r.status === "awarded").length,
    };
  }, [query.data]);

  const openRfq = (rfq: RfqDetails) => {
    router.push(`/procurement/rfqs/${rfq.id}`);
  };

  if (!activeProjectId) {
    return (
      <>
        <ProcurementNav />
        <PageHeader
          title={t("title")}
          subtitle={t("subtitle")}
          breadcrumbs={[
            { label: nav("home"), href: "/dashboard" },
            { label: nav("procurement"), href: "/procurement" },
            { label: t("title") },
          ]}
        />
        <EmptyState
          icon={<FileSpreadsheet className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: nav("procurement"), href: "/procurement" },
          { label: t("title") },
        ]}
        actions={
          canCreate ? (
            <Link href="/procurement/rfqs/new">
              <Button>
                <Plus className="h-4 w-4" aria-hidden />
                {t("newRfq")}
              </Button>
            </Link>
          ) : null
        }
      />

      <div className="space-y-4">
        <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
          <Card className="p-4">
            <Overline>{t("kpiTotal")}</Overline>
            <p className="num text-h2 font-semibold text-foreground">{counts.total}</p>
          </Card>
          <Card className="p-4">
            <Overline>{t("statusDraft")}</Overline>
            <p className="num text-h2 font-semibold text-foreground">{counts.draft}</p>
          </Card>
          <Card className="p-4">
            <Overline>{t("statusSent")}</Overline>
            <p className="num text-h2 font-semibold text-foreground">{counts.sent}</p>
          </Card>
          <Card className="p-4">
            <Overline>{t("statusAwarded")}</Overline>
            <p className="num text-h2 font-semibold text-foreground">{counts.awarded}</p>
          </Card>
        </div>

        <Card className="flex flex-wrap items-center gap-3 p-4">
          <Input
            className="h-9 min-w-[200px] flex-1"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t("searchPlaceholder")}
            aria-label={t("searchPlaceholder")}
          />
          <Select
            className="h-9 w-44"
            value={statusFilter}
            onChange={(e) => setStatusFilter(e.target.value)}
            aria-label={t("filterStatus")}
          >
            <option value="">{t("allStatuses")}</option>
            {RFQ_STATUSES.map((status) => (
              <option key={status} value={status}>
                {t(rfqStatusLabelKey(status))}
              </option>
            ))}
          </Select>
        </Card>

        {query.isLoading ? (
          <Card className="h-52 animate-pulse" />
        ) : query.isError ? (
          <EmptyState
            icon={<AlertTriangle className="h-6 w-6" />}
            title={t("loadErrorTitle")}
            description={tErrors(resolveErrorKey(query.error))}
            action={
              <Button variant="outline" onClick={() => query.refetch()}>
                {tCommon("retry")}
              </Button>
            }
          />
        ) : items.length === 0 ? (
          <EmptyState
            icon={<Inbox className="h-6 w-6" />}
            title={t("emptyTitle")}
            description={t("emptyBody")}
            action={
              canCreate ? (
                <Link href="/procurement/rfqs/new">
                  <Button>{t("newRfq")}</Button>
                </Link>
              ) : undefined
            }
          />
        ) : (
          <Card className="overflow-x-auto">
            <table className="w-full border-collapse text-start text-ui">
              <thead>
                <tr className="border-b border-border text-caption text-muted-foreground">
                  <th className="px-4 py-3 text-start font-medium">{t("rfqNumber")}</th>
                  <th className="px-4 py-3 text-start font-medium">{t("rfqTitle")}</th>
                  <th className="px-4 py-3 text-start font-medium">{t("status")}</th>
                  <th className="px-4 py-3 text-start font-medium">{t("deadline")}</th>
                  <th className="px-4 py-3 text-start font-medium">{t("invitationsCount")}</th>
                  <th className="px-4 py-3 text-start font-medium">{t("quotesCount")}</th>
                  <th className="px-4 py-3 text-start font-medium">{t("linkedPo")}</th>
                </tr>
              </thead>
              <tbody>
                {items.map((rfq) => (
                  <tr
                    key={rfq.id}
                    className="cursor-pointer border-b border-border/60 transition-colors last:border-0 hover:bg-hover"
                    onClick={() => openRfq(rfq)}
                  >
                    <td className="num px-4 py-3 font-medium text-foreground">
                      {rfq.rfqNumber}
                    </td>
                    <td className="px-4 py-3 text-foreground">{rfq.title}</td>
                    <td className="px-4 py-3">
                      <StatusChip tone={rfqStatusTone(rfq.status)}>
                        {t(rfqStatusLabelKey(rfq.status))}
                      </StatusChip>
                    </td>
                    <td className="num px-4 py-3 text-muted-foreground">
                      {formatDateValue(rfq.deadlineAt, { locale, numerals })}
                    </td>
                    <td className="num px-4 py-3 text-muted-foreground">
                      {rfq.invitations.length}
                    </td>
                    <td className="num px-4 py-3 text-muted-foreground">
                      {currentQuotes(rfq).length}
                    </td>
                    <td
                      className="px-4 py-3"
                      onClick={(e) => e.stopPropagation()}
                    >
                      {rfq.purchaseOrderId ? (
                        <Link
                          href={`/procurement/purchase-orders/${rfq.purchaseOrderId}`}
                          className="text-caption font-medium text-primary hover:underline"
                        >
                          {t("viewPo")}
                        </Link>
                      ) : (
                        <span className="text-caption text-muted-foreground">—</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </Card>
        )}
      </div>
    </>
  );
}
