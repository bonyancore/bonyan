import { openapiRequest } from "@/lib/api/openapi";

export interface DocumentListItem {
  id: string;
  projectId: string;
  documentTypeCode: string;
  titleAr: string;
  titleEn: string | null;
  disciplineCode: string | null;
  workPackageId: string | null;
  partyId: string | null;
  externalRef: string | null;
  status: string;
  currentRevisionNo: number | null;
  currentRevisionLabel: string | null;
  updatedAt: string;
}

export interface DocumentRevision {
  id: string;
  revisionNo: number;
  revisionLabel: string;
  fileId: string;
  contentSha256: string | null;
  status: string;
  isCurrent: boolean;
  issueDate: string | null;
  receivedDate: string;
  changeNote: string | null;
  decisionCode: string | null;
  decisionNote: string | null;
  decidedAt: string | null;
  decidedBy: string | null;
}

export interface DocumentLink {
  id: string;
  linkType: string;
  targetModule: string;
  targetId: string;
}

export interface DocumentDetail {
  id: string;
  projectId: string;
  documentTypeCode: string;
  titleAr: string;
  titleEn: string | null;
  disciplineCode: string | null;
  workPackageId: string | null;
  partyId: string | null;
  externalRef: string | null;
  status: string;
  currentRevisionNo: number | null;
  currentRevisionLabel: string | null;
  updatedAt: string;
  revisions: DocumentRevision[];
  links: DocumentLink[];
}

export async function listDocuments(
  projectId: string,
  status?: string,
  signal?: AbortSignal,
): Promise<DocumentListItem[]> {
  const res = await openapiRequest("/api/v1/docs/documents", "get", {
    query: { projectId, status: status || undefined } as never,
    signal,
  });
  return (res.data as unknown as DocumentListItem[]) ?? [];
}

export async function getDocument(id: string, signal?: AbortSignal): Promise<DocumentDetail> {
  const res = await openapiRequest("/api/v1/docs/documents/{id}", "get", {
    pathParams: { id },
    signal,
  });
  return res.data as unknown as DocumentDetail;
}

export async function registerDocument(body: {
  projectId: string;
  documentTypeCode: string;
  titleAr: string;
  titleEn?: string | null;
  externalRef?: string | null;
  fileId: string;
  revisionLabel: string;
  issueDate?: string | null;
  disciplineCode?: string | null;
}): Promise<DocumentDetail> {
  const res = await openapiRequest("/api/v1/docs/documents", "post", {
    body: {
      projectId: body.projectId,
      documentTypeCode: body.documentTypeCode,
      titleAr: body.titleAr,
      titleEn: body.titleEn ?? null,
      externalRef: body.externalRef ?? null,
      fileId: body.fileId,
      revisionLabel: body.revisionLabel,
      issueDate: body.issueDate ?? null,
      links: null,
      disciplineCode: body.disciplineCode ?? null,
      workPackageId: null,
      partyId: null,
      receivedDate: null,
    },
  });
  return res.data as unknown as DocumentDetail;
}

export async function addDocumentRevision(
  id: string,
  body: { fileId: string; revisionLabel: string; issueDate?: string | null; changeNote?: string | null },
): Promise<DocumentDetail> {
  const res = await openapiRequest("/api/v1/docs/documents/{id}/revisions", "post", {
    pathParams: { id },
    body: {
      fileId: body.fileId,
      revisionLabel: body.revisionLabel,
      issueDate: body.issueDate ?? null,
      changeNote: body.changeNote ?? null,
    },
  });
  return res.data as unknown as DocumentDetail;
}

export async function recordDocumentDecision(
  id: string,
  revisionId: string,
  body: { decisionCode: string; note?: string | null },
): Promise<DocumentDetail> {
  const res = await openapiRequest(
    "/api/v1/docs/documents/{id}/revisions/{revisionId}/decision",
    "post",
    {
      pathParams: { id, revisionId },
      body: { decisionCode: body.decisionCode, note: body.note ?? null },
    },
  );
  return res.data as unknown as DocumentDetail;
}

export async function voidDocument(id: string): Promise<DocumentDetail> {
  const res = await openapiRequest("/api/v1/docs/documents/{id}/void", "post", {
    pathParams: { id },
  });
  return res.data as unknown as DocumentDetail;
}
