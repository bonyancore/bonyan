import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { getTranslations } from "next-intl/server";
import { ComingSoon } from "@/components/shell/coming-soon";
import { PageHeader } from "@/components/shell/page-header";
import { systemTabs } from "@/config/navigation";
import { ApprovalsPolicies } from "@/features/approvals/approvals-policies";
import { AuditLogAdmin } from "@/features/audit/audit-log-admin";
import { RequirePermission } from "@/features/auth/guard";
import { NotificationsInbox } from "@/features/notifications/notifications-inbox";
import { RolesAdmin } from "@/features/roles/roles-admin";
import { UserRolesAdmin } from "@/features/roles/user-roles-admin";
import { UsersAdmin } from "@/features/users/users-admin";

export const generateStaticParams = () => systemTabs.map(({ slug }) => ({ tab: slug }));

const findTab = (slug: string) => systemTabs.find((tab) => tab.slug === slug);

export const metadata: Metadata = {
  title: "System",
};

export default async function SystemTabPage({ params }: PageProps<"/[locale]/system/[tab]">) {
  const tab = findTab((await params).tab);
  if (!tab) notFound();
  const t = await getTranslations("system");

  if (tab.slug === "roles") {
    return (
      <RequirePermission permission={tab.permission!}>
        <RolesAdmin />
      </RequirePermission>
    );
  }

  if (tab.slug === "approvals") {
    return (
      <RequirePermission permission={tab.permission!}>
        <ApprovalsPolicies />
      </RequirePermission>
    );
  }

  if (tab.slug === "notifications") {
    return <NotificationsInbox />;
  }

  if (tab.slug === "audit") {
    return (
      <RequirePermission permission={tab.permission!}>
        <AuditLogAdmin />
      </RequirePermission>
    );
  }

  if (tab.slug === "users") {
    return (
      <RequirePermission permission={tab.permission!}>
        <div className="space-y-6">
          <UsersAdmin />
          <UserRolesAdmin />
        </div>
      </RequirePermission>
    );
  }

  return (
    <>
      <PageHeader title={t(tab.key)} />
      <ComingSoon />
    </>
  );
}
