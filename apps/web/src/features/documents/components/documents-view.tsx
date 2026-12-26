"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { Download, FileText, Link2, Plus, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, Overline } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { KpiRow } from "@/components/ui/kpi-row";
import { StatTile } from "@/components/ui/stat-tile";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useAuth } from "@/features/auth/auth-provider";
import { useActiveProject } from "@/features/projects/active-project";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  deletePlatformFile,
  getFileDownloadUrl,
  linkPlatformFile,
  uploadPlatformFile,
} from "@/lib/api/files";
import { formatDateValue } from "@/lib/format";
import {
  useAddDocumentRevision,
  useDocument,
  useDocuments,
  useRecordDocumentDecision,
  useRegisterDocument,
  useVoidDocument,
} from "../queries";

export function DocumentsView() {
  const t = useTranslations("documents");
  const tErrors = useTranslations("errors");
  const tCommon = useTranslations("common");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const { activeProjectId } = useActiveProject();
  const { push } = useToast();

  const canView = useCan(PERMISSIONS.DOCS_DOCUMENT_VIEW);
  const canCreate = useCan(PERMISSIONS.DOCS_DOCUMENT_CREATE);
  const canUpdate = useCan(PERMISSIONS.DOCS_DOCUMENT_UPDATE);
  const canDecide = useCan(PERMISSIONS.DOCS_DOCUMENT_RECORD_DECISION);
  const canUpload = useCan(PERMISSIONS.FILE_UPLOAD);
  const canDownload = useCan(PERMISSIONS.FILE_VIEW);

  const [search, setSearch] = useState("");
  const [statusFilter, setStatusFilter] = useState("");
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [registerOpen, setRegisterOpen] = useState(false);
  const [docType, setDocType] = useState("drawing");
  const [titleAr, setTitleAr] = useState("");
  const [titleEn, setTitleEn] = useState("");
  const [revLabel, setRevLabel] = useState("R0");
  const [externalRef, setExternalRef] = useState("");
  const [discipline, setDiscipline] = useState("");
  const [uploadedFileId, setUploadedFileId] = useState("");
  const [uploading, setUploading] = useState(false);
  const [newRevLabel, setNewRevLabel] = useState("");
  const [newRevNote, setNewRevNote] = useState("");
  const [newRevFileId, setNewRevFileId] = useState("");
  const [decisionCode, setDecisionCode] = useState("approved");
  const [decisionNote, setDecisionNote] = useState("");
  const [voidOpen, setVoidOpen] = useState(false);
  const [linkFileId, setLinkFileId] = useState<string | null>(null);
  const [linkEntityType, setLinkEntityType] = useState("");
  const [linkEntityId, setLinkEntityId] = useState("");
  const [deleteFileId, setDeleteFileId] = useState<string | null>(null);
  const [fileBusy, setFileBusy] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);

  const listQuery = useDocuments(activeProjectId ?? undefined, statusFilter || undefined);
  const detailQuery = useDocument(selectedId ?? undefined);
  const registerMutation = useRegisterDocument(activeProjectId ?? undefined);
  const revisionMutation = useAddDocumentRevision(activeProjectId ?? undefined);
  const decisionMutation = useRecordDocumentDecision(activeProjectId ?? undefined);
  const voidMutation = useVoidDocument(activeProjectId ?? undefined);

  const items = useMemo(() => {
    const raw = listQuery.data ?? [];
    const term = search.trim().toLowerCase();
    if (!term) return raw;
    return raw.filter(
      (d) =>
        d.titleAr.toLowerCase().includes(term) ||
        (d.titleEn ?? "").toLowerCase().includes(term) ||
        (d.externalRef ?? "").toLowerCase().includes(term),
    );
  }, [listQuery.data, search]);

  if (!canView) {
    return (
      <>
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }

  if (!activeProjectId) {
    return (
      <>
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState
          icon={<FileText className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  const detail = detailQuery.data;

  return (
    <>
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        actions={
          canCreate && canUpload ? (
            <Button size="sm" onClick={() => setRegisterOpen((prev) => !prev)}>
              <Plus className="h-4 w-4" aria-hidden />
              {t("registerDocument")}
            </Button>
          ) : null
        }
      />

      <div className="space-y-4">
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

        <KpiRow>
          <StatTile label={t("kpiTotal")} value={String(items.length)} />
          <StatTile
            label={t("kpiActive")}
            value={String(items.filter((d) => d.status === "approved" || d.status === "active").length)}
            tone="ok"
          />
          <StatTile
            label={t("kpiPending")}
            value={String(items.filter((d) => d.status === "in_review" || d.status === "submitted" || d.status === "draft").length)}
            tone="warn"
          />
          <StatTile
            label={t("kpiVoid")}
            value={String(items.filter((d) => d.status === "void" || d.status === "superseded").length)}
          />
        </KpiRow>

        {registerOpen ? (
          <Card className="space-y-3 border-s-4 border-primary p-4">
            <Overline>{t("registerDocument")}</Overline>
            <div className="grid gap-3 sm:grid-cols-3">
              <Field id="doc-type" label={t("documentType")}>
                <Select
                  id="doc-type"
                  value={docType}
                  onChange={(e) => setDocType(e.target.value)}
                >
                  <option value="drawing">{t("typeDrawing")}</option>
                  <option value="specification">{t("typeSpec")}</option>
                  <option value="submittal">{t("typeSubmittal")}</option>
                  <option value="rfi">{t("typeRfi")}</option>
                  <option value="report">{t("typeReport")}</option>
                </Select>
              </Field>
              <Field id="doc-title-ar" label={t("titleAr")}>
                <Input
                  id="doc-title-ar"
                  value={titleAr}
                  onChange={(e) => setTitleAr(e.target.value)}
                />
              </Field>
              <Field id="doc-title-en" label={t("titleEn")}>
                <Input
                  id="doc-title-en"
                  value={titleEn}
                  onChange={(e) => setTitleEn(e.target.value)}
                />
              </Field>
              <Field id="doc-rev" label={t("revisionLabel")}>
                <Input
                  id="doc-rev"
                  value={revLabel}
                  onChange={(e) => setRevLabel(e.target.value)}
                />
              </Field>
              <Field id="doc-ref" label={t("externalRef")}>
                <Input
                  id="doc-ref"
                  value={externalRef}
                  onChange={(e) => setExternalRef(e.target.value)}
                />
              </Field>
              <Field id="doc-disc" label={t("discipline")}>
                <Input
                  id="doc-disc"
                  value={discipline}
                  onChange={(e) => setDiscipline(e.target.value)}
                />
              </Field>
            </div>
            <div className="flex flex-wrap items-center gap-3">
              <Input
                type="file"
                disabled={uploading}
                onChange={async (e) => {
                  const file = e.target.files?.[0];
                  e.target.value = "";
                  if (!file) return;
                  setActionError(null);
                  setUploading(true);
                  try {
                    const res = await uploadPlatformFile(file, {
                      projectId: activeProjectId,
                      entityType: "docs.document",
                      category: "document",
                    });
                    setUploadedFileId(res.fileId);
                  } catch (err) {
                    setActionError(
                      err instanceof Error ? err.message : tErrors(resolveErrorKey(err)),
                    );
                  } finally {
                    setUploading(false);
                  }
                }}
              />
              {uploadedFileId ? (
                <Chip tone="ok" marker={false}>
                  {t("fileReady")}
                </Chip>
              ) : null}
            </div>
            <div className="flex justify-end gap-2">
              <Button size="sm" variant="ghost" onClick={() => setRegisterOpen(false)}>
                {t("cancel")}
              </Button>
              <Button
                size="sm"
                disabled={
                  !titleAr.trim() ||
                  !revLabel.trim() ||
                  !uploadedFileId ||
                  registerMutation.isPending
                }
                onClick={() => {
                  setActionError(null);
                  registerMutation.mutate(
                    {
                      projectId: activeProjectId,
                      documentTypeCode: docType,
                      titleAr: titleAr.trim(),
                      titleEn: titleEn.trim() || null,
                      externalRef: externalRef.trim() || null,
                      disciplineCode: discipline.trim() || null,
                      fileId: uploadedFileId,
                      revisionLabel: revLabel.trim(),
                    },
                    {
                      onSuccess: (created) => {
                        setRegisterOpen(false);
                        setTitleAr("");
                        setTitleEn("");
                        setUploadedFileId("");
                        setSelectedId(created.id);
                        push(t("registeredOk"), "ok");
                      },
                      onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                    },
                  );
                }}
              >
                {t("saveDocument")}
              </Button>
            </div>
          </Card>
        ) : null}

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
            aria-label={t("status")}
          >
            <option value="">{t("allStatuses")}</option>
            <option value="active">{t("statusActive")}</option>
            <option value="superseded">{t("statusSuperseded")}</option>
            <option value="archived">{t("statusArchived")}</option>
          </Select>
        </Card>

        {listQuery.isLoading ? (
          <Card className="h-44 animate-pulse" />
        ) : listQuery.isError ? (
          <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => listQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(listQuery.error))}</InfoBanner>
        ) : items.length === 0 ? (
          <EmptyState icon={<FileText className="h-6 w-6" />} title={t("emptyTitle")} />
        ) : (
          <div className="grid gap-4 lg:grid-cols-2">
            <Card className="overflow-hidden">
              <div className="overflow-x-auto">
                <table className="w-full border-collapse text-ui">
                  <thead>
                    <tr className="border-b border-border text-start text-caption text-muted-foreground">
                      <th className="px-3 py-2 text-start font-medium">{t("docTitle")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("documentType")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("revisionLabel")}</th>
                      <th className="px-3 py-2 text-start font-medium">{t("status")}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {items.map((doc) => (
                      <tr
                        key={doc.id}
                        onClick={() => setSelectedId(doc.id)}
                        className={`cursor-pointer border-b border-border last:border-0 hover:bg-hover ${selectedId === doc.id ? "bg-hover" : ""}`}
                      >
                        <td className="px-3 py-2 font-medium text-foreground">
                          {locale === "ar" ? doc.titleAr : doc.titleEn || doc.titleAr}
                        </td>
                        <td className="px-3 py-2 text-muted-foreground">{doc.documentTypeCode}</td>
                        <td className="px-3 py-2"><span className="num">{doc.currentRevisionLabel ?? "—"}</span></td>
                        <td className="px-3 py-2">
                          <StatusChip tone={doc.status === "active" ? "ok" : "neutral"}>
                            {doc.status}
                          </StatusChip>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </Card>

            <Card className="space-y-4 p-5">
              {!selectedId ? (
                <EmptyState icon={<FileText className="h-6 w-6" />} title={t("selectDocument")} />
              ) : detailQuery.isLoading ? (
                <Card className="h-32 animate-pulse" />
              ) : detailQuery.isError ? (
                <InfoBanner tone="danger" action={<Button size="sm" variant="outline" onClick={() => detailQuery.refetch()}>{tCommon("retry")}</Button>}>{tErrors(resolveErrorKey(detailQuery.error))}</InfoBanner>
              ) : detail ? (
                <>
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <Overline>
                      {locale === "ar" ? detail.titleAr : detail.titleEn || detail.titleAr}
                    </Overline>
                    {canUpdate && detail.status.toLowerCase() !== "voided" ? (
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={voidMutation.isPending}
                        onClick={() => setVoidOpen(true)}
                      >
                        {t("voidAction")}
                      </Button>
                    ) : null}
                  </div>
                  <ConfirmDialog
                    open={voidOpen}
                    onOpenChange={setVoidOpen}
                    title={t("voidConfirmTitle")}
                    description={t("voidConfirmBody")}
                    confirmLabel={t("voidAction")}
                    cancelLabel={tCommon("cancel")}
                    tone="danger"
                    loading={voidMutation.isPending}
                    onConfirm={async () => {
                      try {
                        await voidMutation.mutateAsync(detail.id);
                        setVoidOpen(false);
                        setActionError(null);
                      } catch (err) {
                        setActionError(tErrors(resolveErrorKey(err)));
                      }
                    }}
                  />
                  <div className="grid grid-cols-2 gap-2 text-ui">
                    <span className="text-muted-foreground">{t("documentType")}</span>
                    <span>{detail.documentTypeCode}</span>
                    <span className="text-muted-foreground">{t("externalRef")}</span>
                    <span>{detail.externalRef ?? "—"}</span>
                    <span className="text-muted-foreground">{t("discipline")}</span>
                    <span>{detail.disciplineCode ?? "—"}</span>
                  </div>

                  <div className="space-y-2 border-t border-border pt-3">
                    <Overline>{t("revisionsTitle")}</Overline>
                    {detail.revisions.map((rev) => (
                      <div
                        key={rev.id}
                        className="space-y-2 rounded-md border border-border p-3 text-ui"
                      >
                        <div className="flex flex-wrap items-center justify-between gap-2">
                          <div className="flex flex-wrap items-center gap-2">
                            <span className="num font-medium">
                              #{rev.revisionNo} ({rev.revisionLabel})
                            </span>
                            <StatusChip
                              tone={
                                rev.decisionCode === "approved"
                                  ? "ok"
                                  : rev.decisionCode === "rejected"
                                    ? "danger"
                                    : "info"
                              }
                            >
                              {rev.decisionCode ?? rev.status}
                            </StatusChip>
                          </div>
                          <div className="flex flex-wrap items-center gap-2">
                            {canDownload ? (
                              <Button
                                size="sm"
                                variant="outline"
                                onClick={async () => {
                                  try {
                                    const res = await getFileDownloadUrl(rev.fileId);
                                    window.open(res.url, "_blank", "noopener,noreferrer");
                                  } catch (err) {
                                    setActionError(tErrors(resolveErrorKey(err)));
                                  }
                                }}
                              >
                                <Download className="h-3.5 w-3.5" aria-hidden />
                                {t("download")}
                              </Button>
                            ) : null}
                            {canUpdate ? (
                              <>
                                <Button
                                  size="sm"
                                  variant="ghost"
                                  onClick={() => {
                                    setLinkEntityType("");
                                    setLinkEntityId("");
                                    setLinkFileId(rev.fileId);
                                  }}
                                >
                                  <Link2 className="h-3.5 w-3.5" aria-hidden />
                                  {t("linkFile")}
                                </Button>
                                <Button
                                  size="sm"
                                  variant="ghost"
                                  onClick={() => setDeleteFileId(rev.fileId)}
                                >
                                  <Trash2 className="h-3.5 w-3.5" aria-hidden />
                                  {t("deleteFile")}
                                </Button>
                              </>
                            ) : null}
                          </div>
                        </div>
                        <p className="text-caption text-muted-foreground">
                          {formatDateValue(rev.receivedDate, { locale, numerals })}
                          {rev.changeNote ? ` · ${rev.changeNote}` : ""}
                        </p>
                        {rev.decisionNote ? (
                          <p className="text-caption text-foreground">{rev.decisionNote}</p>
                        ) : null}
                        {rev.isCurrent && !rev.decisionCode && canDecide ? (
                          <div className="flex flex-wrap items-end gap-2 border-t border-border/60 pt-2">
                            <Select
                              className="h-8 w-36"
                              value={decisionCode}
                              onChange={(e) => setDecisionCode(e.target.value)}
                              aria-label={t("decision")}
                            >
                              <option value="approved">{t("decisionApproved")}</option>
                              <option value="approved_with_comments">
                                {t("decisionComments")}
                              </option>
                              <option value="rejected">{t("decisionRejected")}</option>
                            </Select>
                            <Input
                              className="h-8 min-w-[140px] flex-1"
                              value={decisionNote}
                              onChange={(e) => setDecisionNote(e.target.value)}
                              placeholder={t("decisionNote")}
                            />
                            <Button
                              size="sm"
                              disabled={decisionMutation.isPending}
                              onClick={() => {
                                setActionError(null);
                                decisionMutation.mutate(
                                  {
                                    id: detail.id,
                                    revisionId: rev.id,
                                    body: {
                                      decisionCode,
                                      note: decisionNote.trim() || null,
                                    },
                                  },
                                  {
                                    onSuccess: () => {
                                      setDecisionNote("");
                                      push(t("decisionSavedOk"), "ok");
                                    },
                                    onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                                  },
                                );
                              }}
                            >
                              {t("recordDecision")}
                            </Button>
                          </div>
                        ) : null}
                      </div>
                    ))}
                  </div>

                  {canUpdate && canUpload ? (
                    <div className="space-y-2 border-t border-border pt-3">
                      <Overline>{t("addRevision")}</Overline>
                      <div className="grid gap-2 sm:grid-cols-2">
                        <Input
                          className="h-8"
                          value={newRevLabel}
                          onChange={(e) => setNewRevLabel(e.target.value)}
                          placeholder={t("revisionLabel")}
                        />
                        <Input
                          className="h-8"
                          value={newRevNote}
                          onChange={(e) => setNewRevNote(e.target.value)}
                          placeholder={t("changeNote")}
                        />
                      </div>
                      <div className="flex flex-wrap items-center justify-between gap-2">
                        <Input
                          type="file"
                          disabled={uploading}
                          onChange={async (e) => {
                            const file = e.target.files?.[0];
                            e.target.value = "";
                            if (!file) return;
                            setUploading(true);
                            try {
                              const res = await uploadPlatformFile(file, {
                                projectId: activeProjectId,
                                entityType: "docs.document",
                                entityId: detail.id,
                                category: "document",
                              });
                              setNewRevFileId(res.fileId);
                            } catch (err) {
                              setActionError(
                                err instanceof Error
                                  ? err.message
                                  : tErrors(resolveErrorKey(err)),
                              );
                            } finally {
                              setUploading(false);
                            }
                          }}
                        />
                        <Button
                          size="sm"
                          disabled={
                            !newRevLabel.trim() || !newRevFileId || revisionMutation.isPending
                          }
                          onClick={() => {
                            setActionError(null);
                            revisionMutation.mutate(
                              {
                                id: detail.id,
                                body: {
                                  fileId: newRevFileId,
                                  revisionLabel: newRevLabel.trim(),
                                  changeNote: newRevNote.trim() || null,
                                },
                              },
                              {
                                onSuccess: () => {
                                  setNewRevLabel("");
                                  setNewRevNote("");
                                  setNewRevFileId("");
                                  push(t("revisionAddedOk"), "ok");
                                },
                                onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                              },
                            );
                          }}
                        >
                          {t("addRevision")}
                        </Button>
                      </div>
                    </div>
                  ) : null}
                </>
              ) : null}
            </Card>
          </div>
        )}
      </div>

      <ConfirmDialog
        open={Boolean(linkFileId)}
        onOpenChange={(open) => !open && setLinkFileId(null)}
        title={t("linkFile")}
        confirmLabel={tCommon("save")}
        cancelLabel={tCommon("cancel")}
        loading={fileBusy}
        disabled={!linkEntityType.trim() || !linkEntityId.trim()}
        onConfirm={async () => {
          if (!linkFileId) return;
          setFileBusy(true);
          try {
            await linkPlatformFile(linkFileId, {
              entityType: linkEntityType.trim(),
              entityId: linkEntityId.trim(),
            });
            setLinkFileId(null);
            setActionError(null);
            push(t("fileLinkedOk"), "ok");
          } catch (err) {
            setActionError(tErrors(resolveErrorKey(err)));
          } finally {
            setFileBusy(false);
          }
        }}
      >
        <div className="space-y-3">
          <Field id="doc-link-type" label={t("entityType")} required>
            <Input id="doc-link-type" dir="ltr" value={linkEntityType} onChange={(e) => setLinkEntityType(e.target.value)} />
          </Field>
          <Field id="doc-link-id" label={t("entityId")} required>
            <Input id="doc-link-id" dir="ltr" value={linkEntityId} onChange={(e) => setLinkEntityId(e.target.value)} />
          </Field>
        </div>
      </ConfirmDialog>

      <ConfirmDialog
        open={Boolean(deleteFileId)}
        onOpenChange={(open) => !open && setDeleteFileId(null)}
        title={t("deleteFile")}
        confirmLabel={t("deleteFile")}
        cancelLabel={tCommon("cancel")}
        tone="danger"
        loading={fileBusy}
        onConfirm={async () => {
          if (!deleteFileId) return;
          setFileBusy(true);
          try {
            await deletePlatformFile(deleteFileId);
            setDeleteFileId(null);
            setActionError(null);
            push(t("fileDeletedOk"), "ok");
            void detailQuery.refetch();
          } catch (err) {
            setActionError(tErrors(resolveErrorKey(err)));
          } finally {
            setFileBusy(false);
          }
        }}
      />
    </>
  );
}
