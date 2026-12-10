"use client";

import { useMemo, useState } from "react";
import { History } from "lucide-react";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Drawer } from "@/components/ui/drawer";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useUserDirectory } from "@/features/users/use-user-directory";
import { resolveErrorKey } from "@/lib/api/errors";
import { useRecordAuditHistory } from "./queries";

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
        ) : items.length === 0 ? (
          <EmptyState title={t("emptyTitle")} description={t("emptyDescription")} />
        ) : (
          <div className="space-y-3">
            {items.map((item) => (
              <div
                key={item.id}
                className="space-y-2 rounded-md border border-border p-3 text-caption"
              >
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <StatusChip tone="primary">{item.action}</StatusChip>
                  <span className="num text-muted-foreground">
                    {item.at.slice(0, 19).replace("T", " ")}
                  </span>
                </div>
                <div className="font-medium text-foreground">
                  {item.userId ? resolveUserName(item.userId) : item.actorType}
                </div>
                {item.reason ? (
                  <div className="text-muted-foreground">{item.reason}</div>
                ) : null}
              </div>
            ))}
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
