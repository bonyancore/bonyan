import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { Card } from "@/components/ui/card";

export const instant = false;

export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("nav");
  return { title: t("tasks") };
}

export default async function TasksPage() {
  const [nav, t] = await Promise.all([
    getTranslations("nav"),
    getTranslations("tasks"),
  ]);

  return (
    <>
      <PageHeader title={nav("tasks")} />
      <Card className="space-y-2 p-5">
        <h2 className="text-h2 text-foreground">{t("unavailableTitle")}</h2>
        <p className="text-ui text-muted-foreground">{t("unavailableBody")}</p>
      </Card>
    </>
  );
}
