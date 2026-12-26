import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";
import { ApiError } from "@/lib/api/client";
import type { SiteRequest } from "./api";

const mockState = vi.hoisted(() => ({
  permissions: [] as string[],
  requests: [] as SiteRequest[],
  detail: undefined as SiteRequest | undefined,
  detailError: null as unknown,
  listError: null as unknown,
}));

vi.mock("./queries", () => ({
  useSiteRequests: () => ({
    data: mockState.listError ? undefined : { data: mockState.requests },
    isLoading: false,
    isError: Boolean(mockState.listError),
    error: mockState.listError,
    refetch: vi.fn(),
  }),
  useSiteRequestQueue: () => ({
    data: { data: mockState.requests },
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  useSiteRequest: () => ({
    data: mockState.detailError ? undefined : mockState.detail ? { data: mockState.detail } : undefined,
    isLoading: false,
    isError: Boolean(mockState.detailError),
    error: mockState.detailError,
    refetch: vi.fn(),
  }),
  useSubmitSiteRequest: () => ({ mutate: vi.fn(), isPending: false }),
  useConfirmSiteRequest: () => ({ mutate: vi.fn(), isPending: false }),
  useRejectSiteRequest: () => ({ mutate: vi.fn(), isPending: false }),
  useReturnSiteRequest: () => ({ mutate: vi.fn(), isPending: false }),
  useCancelSiteRequest: () => ({ mutate: vi.fn(), isPending: false }),
  useCompleteSiteRequest: () => ({ mutate: vi.fn(), isPending: false }),
  useCreateSiteRequest: () => ({ mutate: vi.fn(), isPending: false, resetIdempotencyKey: vi.fn() }),
}));

vi.mock("@/i18n/navigation", () => ({
  useRouter: () => ({ push: vi.fn(), back: vi.fn(), replace: vi.fn() }),
  Link: ({ href, children, ...props }: { href: string; children: React.ReactNode }) => (
    <a href={href} {...props}>
      {children}
    </a>
  ),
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

vi.mock("@/features/projects/active-project", () => ({
  useActiveProject: () => ({
    activeProjectId: "proj-1",
    activeProject: { id: "proj-1", contractCurrency: "SAR" },
  }),
}));

vi.mock("./components/site-request-create-form", () => ({
  SiteRequestCreateForm: () => <div>create-form</div>,
}));

import { SiteRequestDetail } from "./components/site-request-detail";
import { SiteRequestsManager } from "./components/site-requests-manager";

function renderApp(node: React.ReactNode, locale: "ar" | "en" = "en") {
  const qc = new QueryClient();
  return renderToStaticMarkup(
    <QueryClientProvider client={qc}>
      <NextIntlClientProvider locale={locale} messages={locale === "ar" ? arMessages : enMessages}>
        <ToastProvider>{node}</ToastProvider>
      </NextIntlClientProvider>
    </QueryClientProvider>,
  );
}

const request = (overrides: Partial<SiteRequest> = {}): SiteRequest => ({
  id: "sr-1",
  requestNo: "SR-0087",
  projectId: "proj-1",
  workPackageId: "wp-1",
  activityId: null,
  zoneId: null,
  clientRequestId: "client-1",
  requestedBy: "u1",
  confirmedBy: null,
  neededByDate: "2026-12-20",
  requestType: "material",
  priority: "urgent",
  currency: "SAR",
  status: "submitted",
  decisionNote: null,
  notes: null,
  lines: [
    {
      id: "l1",
      lineNo: 1,
      costCodeId: "cc-1",
      materialId: null,
      itemDescription: "Cement bags",
      quantity: 10,
      unitCode: "bag",
      neededByDate: "2026-12-20",
      estimatedUnitPrice: 55,
    },
  ],
  rowVersion: 3,
  ...overrides,
});

describe("Site Requests screens", () => {
  it("renders the request list with type, priority, status and total", () => {
    mockState.permissions = ["planning.site_request.view", "planning.site_request.create"];
    mockState.listError = null;
    mockState.requests = [request()];

    const html = renderApp(<SiteRequestsManager />, "en");
    expect(html).toContain("SR-0087");
    expect(html).toContain("Material");
    expect(html).toContain("Urgent");
    expect(html).toContain("Submitted");
    expect(html).toContain("550");
  });

  it("hides the queue tab and create action without permission", () => {
    mockState.permissions = ["planning.site_request.view"];
    mockState.requests = [request()];

    const html = renderApp(<SiteRequestsManager />, "en");
    expect(html).not.toContain("Approval queue");
    expect(html).not.toContain("New request");
  });

  it("shows the queue tab for a confirmer", () => {
    mockState.permissions = ["planning.site_request.view", "planning.site_request.confirm"];
    mockState.requests = [request()];

    const html = renderApp(<SiteRequestsManager />, "en");
    expect(html).toContain("Approval queue");
  });

  it("renders the empty state when there are no requests", () => {
    mockState.permissions = ["planning.site_request.view"];
    mockState.requests = [];

    const html = renderApp(<SiteRequestsManager />, "en");
    expect(html).toContain("No site requests yet");
  });

  it("renders a translatable error when the list fails", () => {
    mockState.permissions = ["planning.site_request.view"];
    mockState.listError = new ApiError(403, { title: "Forbidden", status: 403 });

    const html = renderApp(<SiteRequestsManager />, "en");
    expect(html).toContain('role="alert"');
    expect(html).toContain("You do not have permission to perform this action.");
  });

  it("renders the detail with lifecycle actions for a confirmer", () => {
    mockState.permissions = [
      "planning.site_request.view",
      "planning.site_request.create",
      "planning.site_request.confirm",
    ];
    mockState.detailError = null;
    mockState.detail = request();

    const html = renderApp(<SiteRequestDetail requestId="sr-1" />, "en");
    expect(html).toContain("SR-0087");
    expect(html).toContain("Cement bags");
    expect(html).toContain("Confirm");
    expect(html).toContain("Return");
    expect(html).toContain("Reject");
  });

  it("hides decision actions from a viewer without confirm permission", () => {
    mockState.permissions = ["planning.site_request.view"];
    mockState.detail = request();

    const html = renderApp(<SiteRequestDetail requestId="sr-1" />, "en");
    expect(html).not.toContain(">Confirm<");
    expect(html).not.toContain(">Reject<");
  });

  it("offers submit only while the request is a draft", () => {
    mockState.permissions = ["planning.site_request.view", "planning.site_request.create"];
    mockState.detail = request({ status: "draft" });

    const draftHtml = renderApp(<SiteRequestDetail requestId="sr-1" />, "en");
    expect(draftHtml).toContain("Submit for approval");

    mockState.detail = request({ status: "confirmed" });
    const confirmedHtml = renderApp(<SiteRequestDetail requestId="sr-1" />, "en");
    expect(confirmedHtml).not.toContain("Submit for approval");
  });

  it("marks pricing as hidden when the backend withholds unit prices", () => {
    mockState.permissions = ["planning.site_request.view"];
    mockState.detail = request({
      lines: [
        {
          id: "l1",
          lineNo: 1,
          costCodeId: "cc-1",
          materialId: null,
          itemDescription: "Cement bags",
          quantity: 10,
          unitCode: "bag",
          neededByDate: "2026-12-20",
          estimatedUnitPrice: null,
        },
      ],
    });

    const html = renderApp(<SiteRequestDetail requestId="sr-1" />, "en");
    expect(html).toContain("Pricing not available");
  });

  it("renders the not-found state when the request cannot be loaded", () => {
    mockState.permissions = ["planning.site_request.view"];
    mockState.detailError = new ApiError(404, { title: "Not found", status: 404 });

    const html = renderApp(<SiteRequestDetail requestId="sr-404" />, "en");
    expect(html).toContain("not found");
  });

  it("renders Arabic labels for the same request", () => {
    mockState.permissions = ["planning.site_request.view", "planning.site_request.confirm"];
    mockState.detailError = null;
    mockState.detail = request();

    const html = renderApp(<SiteRequestDetail requestId="sr-1" />, "ar");
    expect(html).toContain("SR-0087");
    expect(html).toContain("مواد");
  });
});
