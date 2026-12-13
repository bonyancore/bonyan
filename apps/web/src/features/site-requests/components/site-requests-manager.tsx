"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "@/i18n/navigation";
import { useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, ClipboardList, Inbox, Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { EmptyState } from "@/components/ui/empty-state";
import { Select } from "@/components/ui/field";
import { StatusChip } from "@/components/ui/status-chip";
import { Tab, Tabs, TabProvider } from "@/components/ui/tabs";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import type { SiteRequest } from "../api";
import { SITE_REQUEST_STATUSES } from "../api";
import { hasUnpricedLines, requestTotal } from "../model";
import { useSiteRequestQueue, useSiteRequests } from "../queries";
import { priorityLabelKey, priorityTone, statusLabelKey, statusTone, typeLabelKey } from "../status";
import { SiteRequestCreateForm } from "./site-request-create-form";

type TabValue = "mine" | "queue";

export function SiteRequestsManager() {
  const t = useTranslations("siteRequests");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { can, user } = useAuth();
  const router = useRouter();
  const numerals = user?.numerals ?? null;
  const { activeProject, activeProjectId } = useActiveProject();
  const { push } = useToast();
  const qc = useQueryClient();

  const canCreate = can(PERMISSIONS.SITE_REQUEST_CREATE);
  const canConfirm = can(PERMISSIONS.SITE_REQUEST_CONFIRM);

  const [tab, setTab] = useState<TabValue>("mine");
  const [statusFilter, setStatusFilter] = useState<string>("");
  const [creating, setCreating] = useState(false);

  const mineQuery = useSiteRequests(activeProjectId ?? undefined);
  const queueQuery = useSiteRequestQueue(activeProjectId ?? undefined, canConfirm && tab === "queue");

  const activeQuery = tab === "queue" ? queueQuery : mineQuery;
  const requests = useMemo(() => activeQuery.data?.data ?? [], [activeQuery.data]);

  const filtered = useMemo(
    () => (statusFilter ? requests.filter((r) => r.status === statusFilter) : requests),
    [requests, statusFilter],
  );

  const currency = activeProject?.contractCurrency ?? "";

  const openRequest = (request: SiteRequest) => {
    router.push(`/site/requests/${request.id}`);
  };

  if (!activeProjectId) {
    return (
      <>
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState
          icon={<ClipboardList className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  if (creating) {
    return (
      <SiteRequestCreateForm
        projectId={activeProjectId}
        currency={currency}
        onCancel={() => setCreating(false)}
        onCreated={(request) => {
          setCreating(false);
          push(t("createdOk"), "ok");
          qc.invalidateQueries();
          router.push(`/site/requests/${request.id}`);
        }}
      />
    );
  }

  return (
    <>
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          canCreate ? (
            <Button onClick={() => setCreating(true)}>
              <Plus className="h-4 w-4" />
              {t("newRequest")}
            </Button>
          ) : null
        }
      />

      <div className="space-y-4">
        <div className="flex flex-wrap items-end justify-between gap-3">
          <TabProvider value={tab} onValueChange={(value) => setTab(value as TabValue)}>
            <Tabs value={tab} onValueChange={(value) => setTab(value as TabValue)} label={t("title")}>
              <Tab value="mine" label={t("tabMine")} />
              {canConfirm ? <Tab value="queue" label={t("tabQueue")} /> : null}
            </Tabs>
          </TabProvider>

          <div className="flex items-end gap-2">
            <label className="text-caption text-muted-foreground" htmlFor="site-request-status-filter">
              {t("filterStatus")}
            </label>
            <Select
              id="site-request-status-filter"
              className="h-9 w-44"
              value={statusFilter}
              onChange={(event) => setStatusFilter(event.target.value)}
            >
              <option value="">{t("allStatuses")}</option>
              {SITE_REQUEST_STATUSES.map((status) => (
                <option key={status} value={status}>
                  {t(statusLabelKey(status))}
                </option>
              ))}
            </Select>
          </div>
        </div>

        {tab === "queue" ? (
          <p className="text-caption text-muted-foreground">{t("queueSubtitle")}</p>
        ) : null}

        {activeQuery.isLoading ? (
          <div className="space-y-2" role="status" aria-live="polite">
            {[0, 1, 2].map((i) => (
              <Card key={i} className="h-20 animate-pulse" />
            ))}
            <span className="sr-only">{t("loadError")}</span>
          </div>
        ) : activeQuery.isError ? (
          <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
            <div className="flex items-center gap-2 text-ui text-danger-900">
              <AlertTriangle className="h-4 w-4" />
              <span role="alert">{tErrors(resolveErrorKey(activeQuery.error))}</span>
            </div>
            <Button variant="outline" size="sm" onClick={() => activeQuery.refetch()}>
              {t("retry")}
            </Button>
          </Card>
        ) : filtered.length === 0 ? (
          <EmptyState
            icon={<Inbox className="h-6 w-6" />}
            title={
              statusFilter
                ? t("emptyFilteredTitle")
                : tab === "queue"
                  ? t("queueEmptyTitle")
                  : t("emptyTitle")
            }
            description={
              statusFilter
                ? t("emptyFilteredBody")
                : tab === "queue"
                  ? t("queueEmptyBody")
                  : t("emptyBody")
            }
            action={
              statusFilter ? (
                <Button variant="outline" size="sm" onClick={() => setStatusFilter("")}>
                  {t("clearFilter")}
                </Button>
              ) : canCreate && tab === "mine" ? (
                <Button size="sm" onClick={() => setCreating(true)}>
                  <Plus className="h-4 w-4" />
                  {t("newRequest")}
                </Button>
              ) : null
            }
          />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("requestNo")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("type")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("priority")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("status")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("neededBy")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("lines")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("total")}</th>
                  </tr>
                </thead>
                <tbody>
                  {filtered.map((request) => {
                    const total = requestTotal(request.lines);
                    const partial = hasUnpricedLines(request.lines);
                    return (
                      <tr
                        key={request.id}
                        className="cursor-pointer border-b border-border last:border-0 hover:bg-hover"
                        onClick={() => openRequest(request)}
                        tabIndex={0}
                        onKeyDown={(event) => {
                          if (event.key === "Enter" || event.key === " ") {
                            event.preventDefault();
                            openRequest(request);
                          }
                        }}
                      >
                        <td className="px-4 py-3 font-medium text-foreground">{request.requestNo}</td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {t(typeLabelKey(request.requestType))}
                        </td>
                        <td className="px-4 py-3">
                          <Chip tone={priorityTone(request.priority)}>
                            {t(priorityLabelKey(request.priority))}
                          </Chip>
                        </td>
                        <td className="px-4 py-3">
                          <StatusChip tone={statusTone(request.status)}>
                            {t(statusLabelKey(request.status))}
                          </StatusChip>
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {formatDateValue(request.neededByDate, { locale, numerals })}
                        </td>
                        <td className="px-4 py-3 text-muted-foreground">{request.lines.length}</td>
                        <td className="px-4 py-3 text-muted-foreground">
                          {total == null
                            ? t("pricingHidden")
                            : `${formatCurrency(total, request.currency, { locale, numerals })}${partial ? ` · ${t("partialTotal")}` : ""}`}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </Card>
        )}
      </div>
    </>
  );
}
