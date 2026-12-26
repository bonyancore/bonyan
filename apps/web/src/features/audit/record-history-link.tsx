"use client";

import { useMemo, useState } from "react";
import { History } from "lucide-react";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Drawer } from "@/components/ui/drawer";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { WorkflowTimeline } from "@/components/ui/workflow-timeline";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useUserDirectory } from "@/features/users/use-user-directory";
import { resolveErrorKey } from "@/lib/api/errors";
import { stateForAuditAction } from "@/lib/status-maps";
import { useRecordAuditHistory } from "./queries";

const VISIBLE_EVENTS = 10;

export function RecordHistoryLink({
  entityType,
  entityId,
}: {
  entityType: string;
  entityId: string;
}) {
  const t = useTranslations("audit");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const canViewRecord = useCan(PERMISSIONS.AUDIT_VIEW_RECORD);
  const { resolveUserName } = useUserDirectory();
  const [open, setOpen] = useState(false);

  const {
    data,
    isLoading,
    isError,
    error,
    hasNextPage,
    fetchNextPage,
  } = useRecordAuditHistory(entityType, entityId, open && canViewRecord);

  const items = useMemo(
    () => data?.pages.flatMap((p) => p.items) ?? [],
    [data],
  );

  const events = useMemo(
    () =>
      items.map((item) => ({
        id: item.id,
        timestamp: item.at.slice(0, 19).replace("T", " "),
        title: item.action,
        actor: item.userId ? resolveUserName(item.userId) : item.actorType,
        detail: item.reason ?? undefined,
        state: stateForAuditAction(item.action),
      })),
    [items, resolveUserName],
  );

  if (!canViewRecord) {
    return null;
  }

  return (
    <>
      <Button size="sm" variant="outline" onClick={() => setOpen(true)}>
        <History className="size-3.5" aria-hidden />
        <span>{t("recordHistory")}</span>
      </Button>

      <Drawer
        open={open}
        onOpenChange={setOpen}
        title={t("recordHistory")}
        description={`${entityType} · ${entityId}`}
        closeLabel={tCommon("cancel")}
        size="lg"
      >
        {isLoading ? (
          <div className="space-y-3">
            <div className="h-16 animate-pulse rounded bg-sand-200" />
            <div className="h-16 animate-pulse rounded bg-sand-200" />
          </div>
        ) : isError ? (
          <InfoBanner tone="danger">{tErrors(resolveErrorKey(error))}</InfoBanner>
        ) : events.length === 0 ? (
          <EmptyState title={t("emptyTitle")} description={t("emptyDescription")} />
        ) : (
          <div className="space-y-4">
            <WorkflowTimeline
              events={events}
              maxVisible={VISIBLE_EVENTS}
              olderLabel={t("olderEvents", {
                count: Math.max(0, events.length - VISIBLE_EVENTS),
              })}
            />
            {hasNextPage ? (
              <Button variant="outline" onClick={() => fetchNextPage()}>
                {t("loadMore")}
              </Button>
            ) : null}
          </div>
        )}
      </Drawer>
    </>
  );
}
