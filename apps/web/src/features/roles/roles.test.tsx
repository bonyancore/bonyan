import * as React from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NextIntlClientProvider } from "next-intl";
import { describe, expect, it, vi } from "vitest";
import arMessages from "../../../messages/ar.json";
import enMessages from "../../../messages/en.json";
import { ToastProvider } from "@/components/ui/toast";

vi.mock("./queries", () => ({
  useRoles: () => ({
    data: [
      {
        id: "r1",
        code: "project_manager",
        nameAr: "مدير المشروع",
        nameEn: "Project Manager",
        description: null,
        kind: "system",
        audience: "internal",
        isAssignable: true,
      },
    ],
    isLoading: false,
    isError: false,
    error: null,
    refetch: vi.fn(),
  }),
  usePermissionsCatalogue: () => ({
    data: [
      {
        code: "platform.approval.decide",
        module: "platform",
        resource: "approval",
        action: "decide",
        nameAr: "اتخاذ قرار الاعتماد",
        nameEn: "Decide Approval",
        description: "",
        isAmountLimited: true,
        isProjectScoped: true,
        isSensitive: false,
        minPlan: "starter",
        release: "R1",
      },
    ],
  }),
  useRoleDetailsMap: () =>
    new Map([
      [
        "r1",
        {
          id: "r1",
          code: "project_manager",
          nameAr: "مدير المشروع",
          nameEn: "Project Manager",
          description: null,
          kind: "system",
          audience: "internal",
          isAssignable: true,
          permissions: [
            {
              permissionCode: "platform.approval.decide",
              nameAr: "اتخاذ قرار الاعتماد",
              nameEn: "Decide Approval",
              description: "",
              fieldScope: "all",
              isSensitive: false,
            },
          ],
          limits: [],
        },
      ],
    ]),
  useCreateRole: () => ({ mutateAsync: vi.fn(), isPending: false }),
  useRoleDetail: () => ({ data: undefined }),
  useDeleteRole: () => ({ mutateAsync: vi.fn(), isPending: false }),
  useSetRolePermissions: () => ({ mutateAsync: vi.fn(), isPending: false }),
  useSetRoleLimits: () => ({ mutateAsync: vi.fn(), isPending: false }),
}));

import { RolesAdmin } from "./roles-admin";

describe("RolesAdmin", () => {
  it("renders the Arabic roles capability matrix and security banner", () => {
    const qc = new QueryClient();
    const html = renderToStaticMarkup(
      <QueryClientProvider client={qc}>
        <NextIntlClientProvider locale="ar" messages={arMessages}>
          <ToastProvider>
            <RolesAdmin />
          </ToastProvider>
        </NextIntlClientProvider>
      </QueryClientProvider>,
    );

    expect(html).toContain("الأدوار والصلاحيات");
    expect(html).toContain("ماذا يستطيع كل دور");
    expect(html).toContain("مدير المشروع");
    expect(html).toContain("نظامي");
    expect(html).toContain("نعم");
    expect(html).toContain("مهندس الموقع لا يرى الأسعار ولا الميزانية");

    const enHtml = renderToStaticMarkup(
      <QueryClientProvider client={qc}>
        <NextIntlClientProvider locale="en" messages={enMessages}>
          <ToastProvider>
            <RolesAdmin />
          </ToastProvider>
        </NextIntlClientProvider>
      </QueryClientProvider>,
    );
    expect(enHtml).toContain("Roles &amp; Permissions");
    expect(enHtml).toContain("Project Manager");
  });
});
