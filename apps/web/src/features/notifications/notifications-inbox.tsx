"use client";

import { useMemo, useRef, useState } from "react";
import { Archive, ArrowUpRight, Bell, Check, ChevronRight, SearchX } from "lucide-react";
import { useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Drawer } from "@/components/ui/drawer";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useActiveProject } from "@/features/projects/active-project";
import { useRouter } from "@/i18n/navigation";
import { resolveErrorKey } from "@/lib/api/errors";
import type { NotificationDto } from "./api";
import { resolveNotificationAction } from "./notification-action-resolver";
import {
  NotificationDetailDrawer,
  notificationCategoryLabel,
} from "./notification-detail-drawer";
import { PreferencesMatrix } from "./preferences-matrix";
import {
  useArchiveNotification,
  useMarkAllNotificationsRead,
  useMarkNotificationRead,
  useNotificationInbox,
  useNotificationTemplates,
  useUpdateNotificationTemplate,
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
  const { push } = useToast();
  const { activeProject, activeProjectId, activateProject } = useActiveProject();
  const canManageTemplates = useCan(PERMISSIONS.NOTIFICATION_MANAGE_TEMPLATES);

  const [detailNotification, setDetailNotification] = useState<NotificationDto | null>(null);
  const [detailOpen, setDetailOpen] = useState(false);
  const [detailError, setDetailError] = useState<string | null>(null);
  const [actionPending, setActionPending] = useState(false);
  const transitionInFlightRef = useRef(false);
  const [unreadOnly, setUnreadOnly] = useState(false);
  const [includeArchived, setIncludeArchived] = useState(false);
  const [search, setSearch] = useState("");
  const [moduleFilter, setModuleFilter] = useState("");
  const [editingTemplate, setEditingTemplate] = useState<
    (typeof templates)[number] | null
  >(null);
  const [editSubject, setEditSubject] = useState("");
  const [editBody, setEditBody] = useState("");
  const [editStatus, setEditStatus] = useState("active");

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
  const updateTemplate = useUpdateNotificationTemplate();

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

  const openDrawerFor = (item: NotificationDto, errorMessage: string | null = null) => {
    setDetailNotification(item);
    setDetailError(errorMessage);
    setDetailOpen(true);
  };

  const navigateWithProjectContext = async (
    item: NotificationDto,
    href: string,
  ): Promise<boolean> => {
    if (item.projectId && item.projectId !== activeProjectId) {
      const switched = await activateProject(item.projectId);
      if (!switched) {
        push(t("projectSwitchError"), "danger");
        return false;
      }
    }
    router.push(href);
    return true;
  };

  const handleOpenNotification = async (item: NotificationDto) => {
    if (transitionInFlightRef.current) return;
    transitionInFlightRef.current = true;
    setActionPending(true);

    try {
      const action = resolveNotificationAction(item);

      // Optimistic mark-read: start it and never block navigation on the network.
      if (!item.isRead) {
        markRead.mutate(item.id);
      }

      if (action.type === "navigate") {
        const opened = await navigateWithProjectContext(item, action.href);
        if (!opened) {
          openDrawerFor({ ...item, isRead: true }, t("projectSwitchError"));
        }
        return;
      }

      openDrawerFor(item.isRead ? item : { ...item, isRead: true });
    } finally {
      transitionInFlightRef.current = false;
      setActionPending(false);
    }
  };

  const detailAction = useMemo(
    () =>
      detailNotification
        ? resolveNotificationAction(detailNotification)
        : ({ type: "details" } as const),
    [detailNotification],
  );

  const openTemplateEditor = (tpl: (typeof templates)[number]) => {
    setEditingTemplate(tpl);
    setEditSubject(tpl.subject ?? "");
    setEditBody(tpl.body);
    setEditStatus(tpl.status);
  };

  const handleSaveTemplate = async () => {
    if (!editingTemplate) return;
    try {
      await updateTemplate.mutateAsync({
        id: editingTemplate.id,
        body: {
          subject: editSubject || null,
          body: editBody,
          status: editStatus,
        },
      });
      push(t("templateSaved"), "ok");
      setEditingTemplate(null);
    } catch (err) {
      push(tErrors(resolveErrorKey(err)), "danger");
    }
  };

  const handleOpenRelatedAction = async () => {
    if (!detailNotification || transitionInFlightRef.current) return;
    const action = resolveNotificationAction(detailNotification);
    const href = action.type === "navigate" ? action.href : action.relatedHref;
    if (!href) return;
    transitionInFlightRef.current = true;
    setActionPending(true);
    setDetailError(null);
    try {
      const opened = await navigateWithProjectContext(detailNotification, href);
      if (opened) {
        setDetailOpen(false);
      } else {
        setDetailError(t("projectSwitchError"));
      }
    } finally {
      transitionInFlightRef.current = false;
      setActionPending(false);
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
            const action = resolveNotificationAction(item);
            const opensDetails = action.type === "details";
            return (
              <div
                key={item.id}
                className="flex items-stretch gap-2 p-2 transition-colors hover:bg-hover/30"
              >
                <button
                  type="button"
                  onClick={() => void handleOpenNotification(item)}
                  aria-label={`${item.title || t("untitled")} — ${
                    opensDetails ? t("openDetailsHint") : t("openRelatedHint")
                  }`}
                  className="group flex min-w-0 flex-1 items-start gap-3 rounded-md p-2 text-start transition-colors hover:bg-hover/50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
                >
                  <span className="flex min-w-0 flex-1 flex-col gap-1.5">
                    <span className="flex flex-wrap items-center gap-2">
                      {!item.isRead ? (
                        <span
                          aria-label={t("unreadBadge")}
                          className="inline-block size-2 rounded-full bg-primary"
                        />
                      ) : null}
                      {renderPriorityChip(item)}
                      <span className="text-caption text-muted-foreground">
                        {notificationCategoryLabel(item.category, t)}
                      </span>
                    </span>
                    <span className="block font-semibold text-foreground group-hover:text-primary group-hover:underline">
                      {item.title || t("untitled")}
                    </span>
                    {item.body ? (
                      <span className="block text-caption text-muted-foreground">
                        {item.body}
                      </span>
                    ) : null}
                  </span>
                  <span
                    aria-hidden
                    className="mt-0.5 inline-flex size-7 shrink-0 items-center justify-center rounded-md text-muted-foreground transition-colors group-hover:bg-hover group-hover:text-foreground"
                  >
                    {opensDetails ? (
                      <ChevronRight className="size-4 rtl:-scale-x-100" />
                    ) : (
                      <ArrowUpRight className="size-4" />
                    )}
                  </span>
                </button>

                <div className="flex shrink-0 items-center gap-1 pe-1">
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

      <NotificationDetailDrawer
        notification={detailNotification}
        open={detailOpen}
        onOpenChange={(open) => {
          setDetailOpen(open);
          if (!open) setDetailError(null);
        }}
        action={detailAction}
        actionError={detailError}
        actionPending={actionPending}
        onOpenRelatedAction={() => void handleOpenRelatedAction()}
      />

      <PreferencesMatrix />

      <InfoBanner tone="warn">{t("mandatoryBanner")}</InfoBanner>

      {canManageTemplates ? (
        <Card className="space-y-3 p-5">
          <h2 className="text-h2 text-foreground">{t("templatesTitle")}</h2>
          {templates.length === 0 ? (
            <p className="text-caption text-muted-foreground">—</p>
          ) : (
            <div className="divide-y divide-border">
              {templates.map((tpl) => (
                <div key={tpl.id} className="flex items-center justify-between gap-3 py-2.5">
                  <div className="min-w-0">
                    <div className="font-medium text-foreground">
                      {tpl.subject || tpl.code}
                    </div>
                    <div className="text-caption text-muted-foreground">
                      {tpl.code} · {tpl.channel} · {tpl.locale}
                    </div>
                  </div>
                  <div className="flex items-center gap-2">
                    <StatusChip tone={tpl.isMandatory ? "warn" : "neutral"}>
                      {tpl.category}
                    </StatusChip>
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() => openTemplateEditor(tpl)}
                    >
                      {t("editTemplate")}
                    </Button>
                  </div>
                </div>
              ))}
            </div>
          )}
        </Card>
      ) : null}

      <Drawer
        open={editingTemplate !== null}
        onOpenChange={(open) => {
          if (!open) setEditingTemplate(null);
        }}
        title={t("templatesTitle")}
        description={editingTemplate?.code}
        size="lg"
        footer={
          <>
            <Button variant="ghost" onClick={() => setEditingTemplate(null)}>
              {t("cancel") ?? "Cancel"}
            </Button>
            <Button
              onClick={() => void handleSaveTemplate()}
              disabled={updateTemplate.isPending || !editBody.trim()}
            >
              {updateTemplate.isPending ? t("saving") : t("save")}
            </Button>
          </>
        }
      >
        <div className="space-y-4">
          <Field id="tpl-subject" label="Subject">
            <Input
              id="tpl-subject"
              value={editSubject}
              onChange={(e) => setEditSubject(e.target.value)}
            />
          </Field>
          <Field id="tpl-body" label="Body">
            <Textarea
              id="tpl-body"
              rows={6}
              value={editBody}
              onChange={(e) => setEditBody(e.target.value)}
            />
          </Field>
          <Field id="tpl-status" label="Status">
            <Select
              id="tpl-status"
              value={editStatus}
              onChange={(e) => setEditStatus(e.target.value)}
            >
              <option value="draft">Draft</option>
              <option value="active">Active</option>
              <option value="retired">Retired</option>
            </Select>
          </Field>
        </div>
      </Drawer>
    </div>
  );
}
