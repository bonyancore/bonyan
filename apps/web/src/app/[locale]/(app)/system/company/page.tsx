import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { SystemTabsNav } from "@/components/shell/system-tabs-nav";
import { RequirePermission } from "@/features/auth/guard";
import { PERMISSIONS } from "@/features/authorization";
import { CompanySettingsView } from "@/features/company-settings/company-settings-view";

export const instant = false;

export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("companySettings");
  return { title: t("title") };
}

export default function CompanySettingsPage() {
  return (
    <RequirePermission permission={[PERMISSIONS.CORE_COMPANY_VIEW, PERMISSIONS.ROLE_VIEW]}>
      <SystemTabsNav />
      <CompanySettingsView />
    </RequirePermission>
  );
}
