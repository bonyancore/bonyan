import { Suspense } from "react";
import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { getTranslations } from "next-intl/server";
import { Boxes, Building2, Calculator, CalendarDays, FileText, Layers, Ruler, Tag, Wallet, Zap } from "lucide-react";
import { PageHeader } from "@/components/shell/page-header";
import { Card } from "@/components/ui/card";
import { InfoBanner } from "@/components/ui/info-banner";
import { Link } from "@/i18n/navigation";
import { systemTabs } from "@/config/navigation";
import { ApprovalsPolicies } from "@/features/approvals/approvals-policies";
import { ApprovalInbox } from "@/features/approvals/approval-inbox";
import { AuditLogAdmin } from "@/features/audit/audit-log-admin";
import { RequirePermission } from "@/features/auth/guard";
import { NotificationsInbox } from "@/features/notifications/notifications-inbox";
import { RolesAdmin } from "@/features/roles/roles-admin";
import { UserRolesAdmin } from "@/features/roles/user-roles-admin";
import { AdminReferenceView } from "@/features/system/admin-reference-view";
import { UsersAdmin } from "@/features/users/users-admin";

export const instant = false;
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
        <Suspense fallback={null}>
          <RolesAdmin />
        </Suspense>
      </RequirePermission>
    );
  }

  if (tab.slug === "approvals") {
    return (
      <RequirePermission permission={tab.permission!}>
        <div className="space-y-6">
          <ApprovalInbox />
          <ApprovalsPolicies />
        </div>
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
          <PageHeader title={t("users")} subtitle={t("usersSubtitle")} />
          <UsersAdmin />
          <UserRolesAdmin />
        </div>
      </RequirePermission>
    );
  }

  if (tab.slug === "master-data") {
    return (
      <>
        <PageHeader title={t("masterData")} subtitle={t("masterDataSubtitle")} />
        <InfoBanner tone="info" title={t("masterDataNoticeTitle")}>
          {t("masterDataNoticeBody")}
        </InfoBanner>
        <div className="grid gap-3 sm:grid-cols-2">
          <Link
            href="/cost-codes"
            className="block rounded-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            <Card className="flex h-full items-start gap-3 p-5 transition-shadow hover:shadow-hover">
              <Tag className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden />
              <span className="flex flex-col gap-1">
                <span className="font-semibold text-foreground">{t("costCodesLink")}</span>
                <span className="text-caption text-muted-foreground">{t("costCodesHint")}</span>
              </span>
            </Card>
          </Link>
          <Link
            href="/cash/receivables"
            className="block rounded-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            <Card className="flex h-full items-start gap-3 p-5 transition-shadow hover:shadow-hover">
              <Wallet className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden />
              <span className="flex flex-col gap-1">
                <span className="font-semibold text-foreground">{t("cashReceivablesLink")}</span>
                <span className="text-caption text-muted-foreground">{t("cashReceivablesHint")}</span>
              </span>
            </Card>
          </Link>
          <Link
            href="/cash/payables"
            className="block rounded-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            <Card className="flex h-full items-start gap-3 p-5 transition-shadow hover:shadow-hover">
              <Wallet className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden />
              <span className="flex flex-col gap-1">
                <span className="font-semibold text-foreground">{t("cashPayablesLink")}</span>
                <span className="text-caption text-muted-foreground">{t("cashPayablesHint")}</span>
              </span>
            </Card>
          </Link>
          <Link
            href="/cost/budgets"
            className="block rounded-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            <Card className="flex h-full items-start gap-3 p-5 transition-shadow hover:shadow-hover">
              <Calculator className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden />
              <span className="flex flex-col gap-1">
                <span className="font-semibold text-foreground">{t("budgetsLink")}</span>
                <span className="text-caption text-muted-foreground">{t("budgetsHint")}</span>
              </span>
            </Card>
          </Link>
          <Link
            href="/cost/periods"
            className="block rounded-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            <Card className="flex h-full items-start gap-3 p-5 transition-shadow hover:shadow-hover">
              <CalendarDays className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden />
              <span className="flex flex-col gap-1">
                <span className="font-semibold text-foreground">{t("costPeriodsLink")}</span>
                <span className="text-caption text-muted-foreground">{t("costPeriodsHint")}</span>
              </span>
            </Card>
          </Link>
          <Link
            href="/cost/ledger"
            className="block rounded-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            <Card className="flex h-full items-start gap-3 p-5 transition-shadow hover:shadow-hover">
              <Layers className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden />
              <span className="flex flex-col gap-1">
                <span className="font-semibold text-foreground">{t("costLedgerLink")}</span>
                <span className="text-caption text-muted-foreground">{t("costLedgerHint")}</span>
              </span>
            </Card>
          </Link>
          <Link
            href="/units"
            className="block rounded-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            <Card className="flex h-full items-start gap-3 p-5 transition-shadow hover:shadow-hover">
              <Ruler className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden />
              <span className="flex flex-col gap-1">
                <span className="font-semibold text-foreground">{t("unitsLink")}</span>
                <span className="text-caption text-muted-foreground">{t("unitsHint")}</span>
              </span>
            </Card>
          </Link>
          <Link
            href="/master-data/materials"
            className="block rounded-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            <Card className="flex h-full items-start gap-3 p-5 transition-shadow hover:shadow-hover">
              <Boxes className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden />
              <span className="flex flex-col gap-1">
                <span className="font-semibold text-foreground">{t("materialsLink")}</span>
                <span className="text-caption text-muted-foreground">{t("materialsHint")}</span>
              </span>
            </Card>
          </Link>
          <Link
            href="/master-data/parties"
            className="block rounded-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            <Card className="flex h-full items-start gap-3 p-5 transition-shadow hover:shadow-hover">
              <Building2 className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden />
              <span className="flex flex-col gap-1">
                <span className="font-semibold text-foreground">{t("partiesLink")}</span>
                <span className="text-caption text-muted-foreground">{t("partiesHint")}</span>
              </span>
            </Card>
          </Link>
          <Link
            href="/documents"
            className="block rounded-lg focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
          >
            <Card className="flex h-full items-start gap-3 p-5 transition-shadow hover:shadow-hover">
              <FileText className="mt-0.5 size-5 shrink-0 text-primary" aria-hidden />
              <span className="flex flex-col gap-1">
                <span className="font-semibold text-foreground">{t("documentsLink")}</span>
                <span className="text-caption text-muted-foreground">{t("documentsHint")}</span>
              </span>
            </Card>
          </Link>
        </div>
        <Suspense fallback={null}>
          <AdminReferenceView />
        </Suspense>
      </>
    );
  }


  return (
    <>
      <PageHeader title={t("automation")} subtitle={t("automationSubtitle")} />
      <Card className="flex flex-col items-center gap-2 px-6 py-10 text-center">
        <Zap className="size-6 text-muted-foreground" aria-hidden />
        <h2 className="text-h2 text-foreground">{t("automationNoticeTitle")}</h2>
        <p className="max-w-md text-caption text-muted-foreground">{t("automationNoticeBody")}</p>
      </Card>
    </>
  );
}
