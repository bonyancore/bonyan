import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { getTranslations } from "next-intl/server";
import { ComingSoon } from "@/components/shell/coming-soon";
import { PageHeader } from "@/components/shell/page-header";
import { systemTabs } from "@/config/navigation";
import { NotificationsInbox } from "@/features/notifications/notifications-inbox";
import { OperatorConsole } from "@/features/operator/operator-console";
import { RolesAdmin } from "@/features/roles/roles-admin";
import { UserRolesAdmin } from "@/features/roles/user-roles-admin";

export const generateStaticParams = () => systemTabs.map(({ slug }) => ({ tab: slug }));

const findTab = (slug: string) => systemTabs.find((tab) => tab.slug === slug);

export const metadata: Metadata = {
  title: "System",
};

export default async function SystemTabPage({ params }: PageProps<"/[locale]/system/[tab]">) {
  const tab = findTab((await params).tab);
  if (!tab) notFound();
  const t = await getTranslations("system");

  return (
    <>
      <PageHeader title={t(tab.key)} />
      {tab.slug === "roles" ? (
        <RolesAdmin />
      ) : tab.slug === "notifications" ? (
        <NotificationsInbox />
      ) : tab.slug === "users" ? (
        <UserRolesAdmin />
      ) : tab.slug === "operator" ? (
        <OperatorConsole />
      ) : (
        <ComingSoon />
      )}
    </>
  );
}
