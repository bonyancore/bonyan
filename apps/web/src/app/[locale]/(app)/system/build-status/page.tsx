import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { RequirePermission } from "@/features/auth/guard";
import { PERMISSIONS } from "@/features/authorization";
import { SystemTabsNav } from "@/components/shell/system-tabs-nav";
import { BuildStatusView } from "@/features/system/build-status-view";

export const instant = false;

export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("buildStatus");
  return { title: t("pageTitle") };
}

export default async function BuildStatusPage() {
  return (
    <RequirePermission
      permission={[PERMISSIONS.ROLE_VIEW, PERMISSIONS.USER_VIEW]}
    >
      <SystemTabsNav />
      <BuildStatusView />
    </RequirePermission>
  );
}
