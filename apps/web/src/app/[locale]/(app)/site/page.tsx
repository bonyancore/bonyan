import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { CalendarRange, ClipboardCheck, ClipboardList, Gauge } from "lucide-react";
import { Card } from "@/components/ui/card";
import { PageHeader } from "@/components/shell/page-header";
import { SiteNav } from "@/features/site-requests/components/site-nav";
import { Link } from "@/i18n/navigation";

export const instant = false;
export const metadata: Metadata = { title: "Site" };

export default async function SitePage() {
  const t = await getTranslations("siteHome");
  const nav = await getTranslations("nav");

  return (
    <>
      <SiteNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        breadcrumbs={[{ label: nav("home"), href: "/dashboard" }, { label: t("title") }]}
      />
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <Link href="/site/requests" className="block focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring">
          <Card className="flex h-full flex-col gap-2 p-5 transition-colors hover:bg-hover">
            <ClipboardList className="h-5 w-5 text-primary" aria-hidden />
            <h2 className="text-h2 text-foreground">{t("requestsTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("requestsBody")}</p>
          </Card>
        </Link>
        <Link href="/site/daily-reports" className="block focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring">
          <Card className="flex h-full flex-col gap-2 p-5 transition-colors hover:bg-hover">
            <ClipboardCheck className="h-5 w-5 text-primary" aria-hidden />
            <h2 className="text-h2 text-foreground">{t("dailyReportsTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("dailyReportsBody")}</p>
          </Card>
        </Link>
        <Link href="/site/progress" className="block focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring">
          <Card className="flex h-full flex-col gap-2 p-5 transition-colors hover:bg-hover">
            <Gauge className="h-5 w-5 text-primary" aria-hidden />
            <h2 className="text-h2 text-foreground">{t("progressTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("progressBody")}</p>
          </Card>
        </Link>
        <Link href="/site/schedule" className="block focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring">
          <Card className="flex h-full flex-col gap-2 p-5 transition-colors hover:bg-hover">
            <CalendarRange className="h-5 w-5 text-primary" aria-hidden />
            <h2 className="text-h2 text-foreground">{t("scheduleTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("scheduleBody")}</p>
          </Card>
        </Link>
      </div>
    </>
  );
}
