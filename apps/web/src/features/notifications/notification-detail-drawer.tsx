"use client";

import { useMemo } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Drawer } from "@/components/ui/drawer";
import { StatusChip } from "@/components/ui/status-chip";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { getFormattingLocale } from "@/lib/format";
import type { NotificationDto } from "./api";
import type { NotificationActionResolution } from "./notification-action-resolver";

const KNOWN_CATEGORY_KEYS = new Set([
  "approval",
  "security",
  "procurement",
  "site",
  "budget",
  "cashflow",
  "core",
  "account",
  "system",
  "file",
  "contracts",
  "task",
]);

const KNOWN_PRIORITY_KEYS = new Set(["normal", "high", "critical", "urgent"]);

export function notificationCategoryLabel(
  category: string,
  t: ReturnType<typeof useTranslations<"notifications">>,
): string {
  const key = category.trim().toLowerCase();
  return KNOWN_CATEGORY_KEYS.has(key) ? t(`categories.${key}` as never) : category;
}

export function notificationPriorityLabel(
  priority: string,
  t: ReturnType<typeof useTranslations<"notifications">>,
): string {
  const key = priority.trim().toLowerCase();
  return KNOWN_PRIORITY_KEYS.has(key) ? t(`priorities.${key}` as never) : priority;
}

function priorityTone(priority: string): "danger" | "warn" | "info" | "neutral" {
  const normalized = priority.toLowerCase();
  if (normalized === "urgent" || normalized === "critical") return "danger";
  if (normalized === "high") return "warn";
  if (normalized === "normal") return "info";
  return "neutral";
}

export function formatNotificationTimestamp(
  createdAt: string,
  locale: string,
  numerals?: string | null,
): string {
  const date = new Date(createdAt);
  if (Number.isNaN(date.getTime())) {
    return createdAt;
  }
  const formatter = new Intl.DateTimeFormat(getFormattingLocale(locale, numerals), {
    dateStyle: "medium",
    timeStyle: "short",
  });
  return formatter.format(date).replace(/[\u200e\u200f\u202a-\u202e]/g, "");
}

export interface NotificationDetailContentProps {
  notification: NotificationDto;
  action: NotificationActionResolution;
}

/**
 * The complete details content, separated from the Drawer shell so it can be rendered and
 * tested independently. Never interprets the notification body as HTML.
 */
export function NotificationDetailContent({
  notification,
  action,
}: NotificationDetailContentProps) {
  const t = useTranslations("notifications");
  const locale = useLocale();
  const { user } = useAuth();
  const { projects } = useActiveProject();

  const project = useMemo(() => {
    if (!notification.projectId) return null;
    return projects.find((item) => item.id === notification.projectId) ?? null;
  }, [notification.projectId, projects]);

  const priorityToneValue = priorityTone(notification.priority);

  return (
    <div className="space-y-6">
      <section className="rounded-lg border border-border bg-card p-4">
        <p className="whitespace-pre-wrap text-ui leading-6 text-foreground">
          {notification.body || t("untitled")}
        </p>
      </section>

      <dl className="grid grid-cols-1 gap-x-6 gap-y-4 sm:grid-cols-2">
        <div className="space-y-1">
          <dt className="text-overline text-ink-600">{t("notificationCategory")}</dt>
          <dd>
            <StatusChip tone="neutral">
              {notificationCategoryLabel(notification.category, t)}
            </StatusChip>
          </dd>
        </div>

        <div className="space-y-1">
          <dt className="text-overline text-ink-600">{t("notificationPriority")}</dt>
          <dd>
            <StatusChip tone={priorityToneValue}>
              {notificationPriorityLabel(notification.priority, t)}
            </StatusChip>
          </dd>
        </div>

        <div className="space-y-1">
          <dt className="text-overline text-ink-600">{t("notificationSource")}</dt>
          <dd className="text-ui text-foreground">
            {notification.module ?? notification.moduleCode ?? notification.category}
          </dd>
        </div>

        <div className="space-y-1">
          <dt className="text-overline text-ink-600">{t("notificationCreatedAt")}</dt>
          <dd className="num text-ui text-foreground">
            <time dateTime={notification.createdAt}>
              {formatNotificationTimestamp(notification.createdAt, locale, user?.numerals)}
            </time>
          </dd>
        </div>

        <div className="space-y-1">
          <dt className="text-overline text-ink-600">{t("notificationReadState")}</dt>
          <dd>
            <StatusChip tone={notification.isRead ? "neutral" : "primary"}>
              {notification.isRead ? t("readStateRead") : t("readStateUnread")}
            </StatusChip>
          </dd>
        </div>

        {project ? (
          <div className="space-y-1">
            <dt className="text-overline text-ink-600">{t("notificationProject")}</dt>
            <dd className="text-ui text-foreground">
              {(locale === "ar"
                ? project.nameAr || project.nameEn || project.code
                : project.nameEn || project.nameAr || project.code) || project.code}
            </dd>
          </div>
        ) : null}
      </dl>

      {action.type === "details" && !action.relatedHref ? (
        <p className="text-caption text-muted-foreground">{t("noRelatedAction")}</p>
      ) : null}
    </div>
  );
}

export interface NotificationDetailDrawerProps {
  notification: NotificationDto | null;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  action: NotificationActionResolution;
  onOpenRelatedAction: () => void;
  actionError?: string | null;
  actionPending?: boolean;
}

export function NotificationDetailDrawer({
  notification,
  open,
  onOpenChange,
  action,
  onOpenRelatedAction,
  actionError,
  actionPending = false,
}: NotificationDetailDrawerProps) {
  const t = useTranslations("notifications");
  const relatedHref = action.type === "navigate" ? action.href : action.relatedHref;
  const relatedLabelKey =
    action.type === "navigate" ? action.actionLabelKey : action.relatedActionLabelKey;

  return (
    <Drawer
      open={open && Boolean(notification)}
      onOpenChange={onOpenChange}
      title={notification?.title || t("untitled")}
      description={t("detailsDescription")}
      closeLabel={t("closeDetails")}
      size="md"
      footer={
        <div className="flex w-full flex-wrap items-center justify-end gap-2">
          <Button variant="outline" size="sm" onClick={() => onOpenChange(false)}>
            {t("closeDetails")}
          </Button>
          {relatedHref && relatedLabelKey ? (
            <Button size="sm" onClick={onOpenRelatedAction} disabled={actionPending}>
              {t(relatedLabelKey as never)}
            </Button>
          ) : null}
        </div>
      }
    >
      {notification ? (
        <div className="space-y-4">
          {actionError ? (
            <div
              role="alert"
              className="rounded-md border border-danger/40 bg-danger/10 px-3 py-2 text-caption text-danger"
            >
              {actionError}
            </div>
          ) : null}
          <NotificationDetailContent notification={notification} action={action} />
        </div>
      ) : null}
    </Drawer>
  );
}
