"use client";

import { useState } from "react";
import { Archive, Check, CheckCheck, Inbox, RefreshCw } from "lucide-react";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import {
  useArchiveNotification,
  useMarkAllNotificationsRead,
  useMarkNotificationRead,
  useNotificationInbox,
} from "./queries";

export function NotificationsInbox() {
  const t = useTranslations("notifications");
  const [unreadOnly, setUnreadOnly] = useState(false);

  const inbox = useNotificationInbox(unreadOnly);
  const markRead = useMarkNotificationRead();
  const archive = useArchiveNotification();
  const markAllRead = useMarkAllNotificationsRead();

  const items = inbox.data?.pages.flatMap((p) => p.items) ?? [];

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2">
          <Button
            type="button"
            variant={unreadOnly ? "outline" : "primary"}
            size="sm"
            onClick={() => setUnreadOnly(false)}
          >
            {t("filterAll")}
          </Button>
          <Button
            type="button"
            variant={unreadOnly ? "primary" : "outline"}
            size="sm"
            onClick={() => setUnreadOnly(true)}
          >
            {t("filterUnread")}
          </Button>
        </div>

        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={markAllRead.isPending || items.length === 0}
          onClick={() => markAllRead.mutate()}
        >
          <CheckCheck className="me-1.5 h-4 w-4" aria-hidden="true" />
          {t("markAllRead")}
        </Button>
      </div>

      {inbox.isLoading ? (
        <div className="space-y-2">
          {[1, 2, 3].map((row) => (
            <Card key={row} className="border border-border bg-card p-4">
              <div className="h-4 w-1/3 animate-pulse rounded bg-sand-200" />
              <div className="mt-2 h-3 w-2/3 animate-pulse rounded bg-sand-200" />
            </Card>
          ))}
        </div>
      ) : inbox.isError ? (
        <Card className="border border-danger-700/30 bg-danger-100 p-6 text-center">
          <p className="text-caption text-danger-900">{t("loadError")}</p>
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="mt-3"
            onClick={() => void inbox.refetch()}
          >
            <RefreshCw className="me-1.5 h-4 w-4" aria-hidden="true" />
            {t("retry")}
          </Button>
        </Card>
      ) : items.length === 0 ? (
        <Card className="border border-border bg-card p-8 text-center">
          <Inbox className="mx-auto mb-2 h-8 w-8 text-muted-foreground" aria-hidden="true" />
          <p className="text-ui font-medium text-foreground">{t("emptyTitle")}</p>
          <p className="mt-1 text-caption text-muted-foreground">{t("emptyDescription")}</p>
        </Card>
      ) : (
        <div className="space-y-2">
          {items.map((item) => (
            <Card
              key={item.id}
              className={`flex items-start justify-between gap-4 border p-4 ${
                item.isRead
                  ? "border-border bg-card"
                  : "border-primary/40 bg-steel-100/40"
              }`}
            >
              <div className="min-w-0 flex-1">
                <div className="flex items-center gap-2">
                  {!item.isRead ? (
                    <span
                      className="h-2 w-2 shrink-0 rounded-full bg-primary"
                      aria-label={t("unreadBadge")}
                    />
                  ) : null}
                  <h3 className="truncate text-ui font-medium text-foreground">
                    {item.title ?? t("untitled")}
                  </h3>
                </div>
                {item.body ? (
                  <p className="mt-1 text-caption text-muted-foreground">{item.body}</p>
                ) : null}
              </div>

              <div className="flex shrink-0 items-center gap-1">
                {!item.isRead ? (
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    aria-label={t("markRead")}
                    disabled={markRead.isPending}
                    onClick={() => markRead.mutate(item.id)}
                  >
                    <Check className="h-4 w-4" aria-hidden="true" />
                  </Button>
                ) : null}
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  aria-label={t("archive")}
                  disabled={archive.isPending}
                  onClick={() => archive.mutate(item.id)}
                >
                  <Archive className="h-4 w-4" aria-hidden="true" />
                </Button>
              </div>
            </Card>
          ))}

          {inbox.hasNextPage ? (
            <div className="pt-2 text-center">
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={inbox.isFetchingNextPage}
                onClick={() => void inbox.fetchNextPage()}
              >
                {inbox.isFetchingNextPage ? t("loadingMore") : t("loadMore")}
              </Button>
            </div>
          ) : null}
        </div>
      )}
    </div>
  );
}
