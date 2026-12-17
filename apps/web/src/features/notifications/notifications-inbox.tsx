"use client";

import { useMemo, useState } from "react";
import { Archive, Bell, Check, SearchX } from "lucide-react";
import { useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useActiveProject } from "@/features/projects/active-project";
import { useRouter } from "@/i18n/navigation";
import { resolveErrorKey } from "@/lib/api/errors";
import type { NotificationDto } from "./api";
import { sourceHrefForNotification } from "./notification-link";
import { PreferencesMatrix } from "./preferences-matrix";
import {
  useArchiveNotification,
  useMarkAllNotificationsRead,
  useMarkNotificationRead,
  useNotificationInbox,
  useNotificationTemplates,
  useUnreadNotificationCount,
} from "./queries";

type DayGroup = "today" | "yesterday" | "older";

function getDayGroup(isoDate: string): DayGroup {
  const target = new Date(isoDate);
  const now = new Date();
  const startOfToday = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime();
  const startOfTarget = new Date(
    target.getFullYear(),
    target.getMonth(),
    target.getDate(),
  ).getTime();
  const diffDays = Math.round((startOfToday - startOfTarget) / 86_400_000);
  if (diffDays <= 0) return "today";
  if (diffDays === 1) return "yesterday";
  return "older";
}

export function NotificationsInbox() {
  const t = useTranslations("notifications");
  const tNav = useTranslations("nav");
  const tErrors = useTranslations("errors");
  const router = useRouter();
  const { activeProject } = useActiveProject();
  const canManageTemplates = useCan(PERMISSIONS.NOTIFICATION_MANAGE_TEMPLATES);

  const [unreadOnly, setUnreadOnly] = useState(false);
  const [includeArchived, setIncludeArchived] = useState(false);
  const [search, setSearch] = useState("");
  const [moduleFilter, setModuleFilter] = useState("");

  const { data: unreadCount = 0 } = useUnreadNotificationCount(true);
  const {
    data,
    isLoading,
    isError,
    error,
    hasNextPage,
    isFetchingNextPage,
    fetchNextPage,
    refetch,
  } = useNotificationInbox(unreadOnly, includeArchived);

  const markRead = useMarkNotificationRead();
  const archive = useArchiveNotification();
  const markAllRead = useMarkAllNotificationsRead();
  const { data: templates = [] } = useNotificationTemplates(canManageTemplates);

  const items = useMemo(
    () => data?.pages.flatMap((page) => page.items) ?? [],
    [data],
  );

  const notificationModule = (item: NotificationDto) =>
    item.module ?? item.moduleCode ?? item.category ?? "";

  const modules = useMemo(
    () => Array.from(new Set(items.map(notificationModule).filter(Boolean))),
    [items],
  );

  const searchTerm = search.trim().toLowerCase();
  const visibleItems = useMemo(() => {
    return items.filter((item) => {
      if (moduleFilter && notificationModule(item) !== moduleFilter) return false;
      if (!searchTerm) return true;
      return `${item.title ?? ""} ${item.body ?? ""} ${item.category ?? ""}`
        .toLowerCase()
        .includes(searchTerm);
    });
  }, [items, moduleFilter, searchTerm]);

  const grouped = useMemo(() => {
    const map: Record<DayGroup, NotificationDto[]> = {
      today: [],
      yesterday: [],
      older: [],
    };
    for (const item of visibleItems) {
      map[getDayGroup(item.createdAt)].push(item);
    }
    return map;
  }, [visibleItems]);

  const handleOpenNotification = async (item: NotificationDto) => {
    if (!item.isRead) {
      await markRead.mutateAsync(item.id);
    }
    const safeLink = sourceHrefForNotification(item);
    if (safeLink) {
      router.push(safeLink);
    }
  };

  const renderPriorityChip = (item: NotificationDto) => {
    if (item.priority?.toLowerCase() === "urgent") {
      return <StatusChip tone="danger">{t("priorityUrgent")}</StatusChip>;
    }
    if (item.category?.toLowerCase() === "approval") {
      return <StatusChip tone="warn">{t("priorityApproval")}</StatusChip>;
    }
    return <StatusChip tone="neutral">{t("priorityInfo")}</StatusChip>;
  };

  const renderGroup = (groupKey: DayGroup, groupTitle: string) => {
    const list = grouped[groupKey];
    if (list.length === 0) return null;

    return (
      <div key={groupKey} className="space-y-2">
        <h3 className="text-overline font-semibold text-ink-600">{groupTitle}</h3>
        <div className="divide-y divide-border rounded-lg border border-border bg-card">
          {list.map((item) => {
            const safeLink = sourceHrefForNotification(item);
            return (
              <div
                key={item.id}
                className="flex flex-wrap items-start justify-between gap-3 p-4 transition-colors hover:bg-hover/40"
              >
                <div className="min-w-0 flex-1 space-y-1.5">
                  <div className="flex flex-wrap items-center gap-2">
                    {!item.isRead ? (
                      <span
                        aria-label={t("unreadBadge")}
                        className="inline-block size-2 rounded-full bg-primary"
                      />
                    ) : null}
                    {renderPriorityChip(item)}
                    <span className="text-caption text-muted-foreground">
                      {item.category}
                    </span>
                  </div>
                  {safeLink ? (
                    <button
                      type="button"
                      onClick={() => handleOpenNotification(item)}
                      className="block text-start font-semibold text-foreground hover:text-primary hover:underline"
                    >
                      {item.title || t("untitled")}
                    </button>
                  ) : (
                    <div className="font-semibold text-foreground">
                      {item.title || t("untitled")}
                    </div>
                  )}
                  {item.body ? (
                    <p className="text-caption text-muted-foreground">{item.body}</p>
                  ) : null}
                </div>

                <div className="flex shrink-0 items-center gap-1">
                  {!item.isRead ? (
                    <Button
                      size="sm"
                      variant="ghost"
                      onClick={() => markRead.mutate(item.id)}
                      disabled={markRead.isPending}
                      title={t("markRead")}
                    >
                      <Check className="size-4" aria-hidden />
                      <span>{t("markRead")}</span>
                    </Button>
                  ) : null}
                  {!item.isArchived ? (
                    <Button
                      size="sm"
                      variant="ghost"
                      onClick={() => archive.mutate(item.id)}
                      disabled={archive.isPending}
                      title={t("archive")}
                    >
                      <Archive className="size-4" aria-hidden />
                    </Button>
                  ) : null}
                </div>
              </div>
            );
          })}
        </div>
      </div>
    );
  };

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="flex items-center gap-1.5 text-caption text-muted-foreground">
          <span>{tNav("system")}</span>
          {activeProject?.code ? (
            <>
              <span>/</span>
              <span className="num font-mono">{activeProject.code}</span>
            </>
          ) : null}
        </div>
        <PageHeader
          title={t("title")}
          subtitle={t("subtitle")}
          action={
            <Button
              variant="outline"
              disabled={unreadCount === 0 || markAllRead.isPending}
              onClick={() => markAllRead.mutate()}
            >
              {t("markAllRead")}
            </Button>
          }
        />
      </div>

      <Card className="space-y-4 p-5">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2" role="group" aria-label={t("filterAll")}>
            <Button
              size="sm"
              variant={!unreadOnly ? "primary" : "outline"}
              onClick={() => setUnreadOnly(false)}
            >
              {t("filterAll")}
            </Button>
            <Button
              size="sm"
              variant={unreadOnly ? "primary" : "outline"}
              onClick={() => setUnreadOnly(true)}
            >
              {t("filterUnread")}
            </Button>
          </div>

          <label className="flex cursor-pointer items-center gap-2 text-caption text-muted-foreground">
            <input
              type="checkbox"
              checked={includeArchived}
              onChange={(e) => setIncludeArchived(e.target.checked)}
              className="size-4 accent-primary"
            />
            <span>{t("showArchived")}</span>
          </label>
        </div>

        {modules.length > 0 ? (
          <Field id="notification-module" label={t("filterModule")}>
            <Select
              id="notification-module"
              value={moduleFilter}
              onChange={(e) => setModuleFilter(e.target.value)}
            >
              <option value="">{t("allModules")}</option>
              {modules.map((module) => (
                <option key={module} value={module}>
                  {module}
                </option>
              ))}
            </Select>
          </Field>
        ) : null}

        <Field id="notification-search" label={t("searchLabel")}>
          <Input
            id="notification-search"
            type="search"
            placeholder={t("searchPlaceholder")}
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
        </Field>

        {isLoading ? (
          <div className="space-y-3">
            {Array.from({ length: 3 }).map((_, idx) => (
              <div key={idx} className="h-16 animate-pulse rounded-md bg-sand-200" />
            ))}
          </div>
        ) : isError ? (
          <InfoBanner
            tone="danger"
            action={
              <Button size="sm" variant="outline" onClick={() => refetch()}>
                {t("retry")}
              </Button>
            }
          >
            {tErrors(resolveErrorKey(error))}
          </InfoBanner>
        ) : items.length === 0 ? (
          <EmptyState
            icon={<Bell className="size-8" aria-hidden />}
            title={t("emptyTitle")}
            description={t("emptyDescription")}
          />
        ) : visibleItems.length === 0 ? (
          <EmptyState
            icon={<SearchX className="size-8" aria-hidden />}
            title={t("noMatchesTitle")}
            description={t("noMatchesDescription")}
            action={
              <Button variant="outline" onClick={() => setSearch("")}>
                {t("clearSearch")}
              </Button>
            }
          />
        ) : (
          <div className="space-y-5">
            {renderGroup("today", t("groupToday"))}
            {renderGroup("yesterday", t("groupYesterday"))}
            {renderGroup("older", t("groupOlder"))}

            {hasNextPage ? (
              <div className="flex justify-center pt-2">
                <Button
                  variant="outline"
                  onClick={() => fetchNextPage()}
                  disabled={isFetchingNextPage}
                >
                  {isFetchingNextPage ? t("loadingMore") : t("loadMore")}
                </Button>
              </div>
            ) : null}
          </div>
        )}
      </Card>

      <PreferencesMatrix />

      <InfoBanner tone="warn">{t("mandatoryBanner")}</InfoBanner>

      {canManageTemplates && templates.length > 0 ? (
        <Card className="space-y-3 p-5">
          <h2 className="text-h2 text-foreground">{t("templatesTitle")}</h2>
          <div className="divide-y divide-border">
            {templates.map((tpl) => (
              <div key={tpl.id} className="flex items-center justify-between gap-3 py-2.5">
                <div>
                  <div className="font-medium text-foreground">
                    {tpl.subject || tpl.code}
                  </div>
                  <div className="text-caption text-muted-foreground">
                    {tpl.code} · {tpl.channel} · {tpl.locale}
                  </div>
                </div>
                <StatusChip tone={tpl.isMandatory ? "warn" : "neutral"}>
                  {tpl.category}
                </StatusChip>
              </div>
            ))}
          </div>
        </Card>
      ) : null}
    </div>
  );
}
