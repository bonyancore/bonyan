"use client";

import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useLocale, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { Pagination } from "@/components/ui/pagination";
import { Link } from "@/i18n/navigation";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useAuthStore } from "@/features/auth/store";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { cancelReturnNote, listReturnNotes, postReturnNote, type ReturnNoteDetail } from "./api";
import { ReturnNoteForm } from "./return-note-form";
import { CancelReturnNoteDialog, ReturnNoteStatusChip } from "./return-note-shared";

export function ReturnNotesList() {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProject, activeProjectId } = useActiveProject();
  const qc = useQueryClient();
  const canView = useCan(PERMISSIONS.RETURN_NOTE_VIEW);
  const canCreate = useCan(PERMISSIONS.RETURN_NOTE_CREATE);
  const canPost = useCan(PERMISSIONS.RETURN_NOTE_POST);
  const canCancel = useCan(PERMISSIONS.RETURN_NOTE_CANCEL);

  const [showCreate, setShowCreate] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);
  const [cancelTarget, setCancelTarget] = useState<ReturnNoteDetail | null>(null);
  const [cancelReason, setCancelReason] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(20);

  const query = useQuery({
    queryKey: tenantQueryKey(tenantId, "return-notes", activeProjectId, page, pageSize),
    queryFn: ({ signal }) =>
      listReturnNotes({ projectId: activeProjectId!, page, pageSize }, signal),
    enabled: Boolean(tenantId && activeProjectId && canView),
    staleTime: 30 * 1000,
  });

  const invalidate = () => {
    qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "return-notes", activeProjectId) });
  };

  const postMutation = useMutation({
    mutationFn: (note: ReturnNoteDetail) => postReturnNote(note.id),
    onSuccess: () => {
      invalidate();
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const cancelMutation = useMutation({
    mutationFn: () => cancelReturnNote(cancelTarget!.id, { reason: cancelReason.trim() }),
    onSuccess: () => {
      invalidate();
      setCancelTarget(null);
      setCancelReason("");
      setActionError(null);
    },
    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
  });

  const rows = useMemo(() => {
    const all = query.data?.items ?? [];
    const q = search.trim().toLowerCase();
    if (!q) return all;
    return all.filter((r) => {
      const label = (r.returnNumber ?? r.id).toLowerCase();
      return (
        label.includes(q) ||
        r.status.toLowerCase().includes(q) ||
        r.reason.toLowerCase().includes(q)
      );
    });
  }, [query.data, search]);

  if (!canView) {
    return <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>;
  }
  if (!activeProjectId) {
    return <EmptyState title={t("noProjectTitle")} description={t("noProjectBody")} />;
  }

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <Input
          className="h-9 max-w-xs"
          placeholder={tCommon("search")}
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
        {canCreate ? (
          <Button size="sm" onClick={() => setShowCreate((v) => !v)}>
            {showCreate ? tCommon("cancel") : t("newReturnNote")}
          </Button>
        ) : null}
      </div>

      {showCreate ? (
        <ReturnNoteForm
          onDone={() => {
            setShowCreate(false);
            invalidate();
          }}
        />
      ) : null}

      {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

      {query.isLoading ? (
        <div className="space-y-2" role="status">
          {[0, 1, 2].map((i) => (
            <Card key={i} className="h-16 animate-pulse" />
          ))}
        </div>
      ) : query.isError ? (
        <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => query.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(query.error))}</InfoBanner>
      ) : rows.length === 0 ? (
        <EmptyState title={t("returnNotesEmpty")} />
      ) : (
        <div className="space-y-2">
          {rows.map((r) => {
            const label = r.returnNumber ?? r.id.slice(0, 8);
            return (
              <Card key={r.id} className="flex flex-wrap items-center justify-between gap-3 p-4">
                <div className="min-w-0 space-y-1">
                  <Link
                    href={`/procurement/return-notes/${r.id}`}
                    className="truncate text-ui font-medium text-primary underline-offset-2 hover:underline"
                  >
                    {label}
                  </Link>
                  <p className="text-caption text-muted-foreground">
                    {r.reason} · {formatDateValue(r.returnDate, { locale, numerals })}
                  </p>
                </div>
                <div className="flex shrink-0 flex-wrap items-center gap-2">
                  <span className="num text-ui">
                    {formatCurrency(r.totalAmount, activeProject?.contractCurrency ?? "", { locale, numerals })}
                  </span>
                  <ReturnNoteStatusChip status={r.status} />
                  {canPost && r.status === "draft" ? (
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={postMutation.isPending}
                      onClick={() => postMutation.mutate(r)}
                    >
                      {t("post")}
                    </Button>
                  ) : null}
                  {canCancel && (r.status === "draft" || r.status === "posted") ? (
                    <Button
                      size="sm"
                      variant="outline"
                      onClick={() => {
                        setCancelReason("");
                        setCancelTarget(r);
                      }}
                    >
                      {tCommon("cancel")}
                    </Button>
                  ) : null}
                </div>
              </Card>
            );
          })}
        </div>
      )}

      {!query.isLoading && !query.isError && (query.data?.totalCount ?? 0) > 0 ? (
        <Pagination
          page={page}
          pageSize={pageSize}
          totalCount={query.data?.totalCount ?? 0}
          onPageChange={setPage}
          onPageSizeChange={(size) => {
            setPageSize(size);
            setPage(1);
          }}
        />
      ) : null}

      <CancelReturnNoteDialog
        open={Boolean(cancelTarget)}
        onOpenChange={(open) => !open && setCancelTarget(null)}
        reason={cancelReason}
        onReasonChange={setCancelReason}
        loading={cancelMutation.isPending}
        onConfirm={() => cancelMutation.mutate()}
      />
    </div>
  );
}
