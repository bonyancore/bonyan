import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { PERMISSIONS } from "@/features/authorization";
import type { DocumentListItem } from "./api";

const mockState = vi.hoisted(() => ({
  permissions: [] as string[],
  docs: [] as DocumentListItem[],
}));

vi.mock("./queries", () => ({
  useDocuments: () => ({
    data: mockState.docs,
    isLoading: false,
    isError: false,
    error: null,
  }),
  useDocument: () => ({
    data: undefined,
    isLoading: false,
    isError: false,
    error: null,
  }),
  useRegisterDocument: () => ({ mutate: vi.fn(), isPending: false }),
  useAddDocumentRevision: () => ({ mutate: vi.fn(), isPending: false }),
  useRecordDocumentDecision: () => ({ mutate: vi.fn(), isPending: false }),
  useVoidDocument: () => ({ mutateAsync: vi.fn(), isPending: false }),
}));

vi.mock("@/features/authorization", async (importOriginal) => {
  const actual = await importOriginal<typeof import("@/features/authorization")>();
  return {
    ...actual,
    useCan: (permission: string) => mockState.permissions.includes(permission),
  };
});

vi.mock("@/features/projects/active-project", () => ({
  useActiveProject: () => ({
    activeProjectId: "proj-1",
    activeProject: { id: "proj-1" },
  }),
}));

vi.mock("@/features/auth/auth-provider", () => ({
  useAuth: () => ({
    user: {
      id: "u1",
      tenantId: "t1",
      numerals: "western",
      locale: "en",
      permissions: mockState.permissions,
    },
    can: (permission: string) => mockState.permissions.includes(permission),
  }),
}));

import { DocumentsView } from "./components/documents-view";

function renderApp(node: React.ReactNode, locale: "ar" | "en" = "en") {
  const qc = new QueryClient();
  return renderToStaticMarkup(
    <QueryClientProvider client={qc}>
      <NextIntlClientProvider
        locale={locale}
        messages={locale === "ar" ? arMessages : enMessages}
      >
        <ToastProvider>{node}</ToastProvider>
      </NextIntlClientProvider>
    </QueryClientProvider>,
  );
}

const sampleDoc: DocumentListItem = {
  id: "doc-1",
  projectId: "proj-1",
  documentTypeCode: "drawing",
  titleAr: "مخطط الأساسات",
  titleEn: "Foundation Drawing",
  disciplineCode: "STR",
  workPackageId: null,
  partyId: null,
  externalRef: "DWG-STR-001",
  status: "active",
  currentRevisionNo: 1,
  currentRevisionLabel: "R0",
  updatedAt: "2026-12-16T12:00:00Z",
};

describe("DocumentsView", () => {
  it("renders document register and gates Register button on create + upload permissions", () => {
    mockState.permissions = [
      PERMISSIONS.DOCS_DOCUMENT_VIEW,
      PERMISSIONS.DOCS_DOCUMENT_CREATE,
      PERMISSIONS.FILE_UPLOAD,
    ];
    mockState.docs = [sampleDoc];

    const html = renderApp(<DocumentsView />);
    expect(html).toContain("Foundation Drawing");
    expect(html).toContain("Register document");
  });

  it("hides Register button without create permission", () => {
    mockState.permissions = [PERMISSIONS.DOCS_DOCUMENT_VIEW];
    mockState.docs = [sampleDoc];

    const html = renderApp(<DocumentsView />);
    expect(html).toContain("Foundation Drawing");
    expect(html).not.toContain("Register document");
  });

  it("renders Arabic labels", () => {
    mockState.permissions = [PERMISSIONS.DOCS_DOCUMENT_VIEW];
    mockState.docs = [sampleDoc];

    const html = renderApp(<DocumentsView />, "ar");
    expect(html).toContain("مستندات المشروع");
    expect(html).toContain("مخطط الأساسات");
  });
});
