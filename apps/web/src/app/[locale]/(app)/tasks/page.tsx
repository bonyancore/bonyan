import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { MyWorkView } from "@/features/my-work/my-work-view";

export const instant = false;

export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("nav");
  return { title: t("tasks") };
}

export default async function TasksPage() {
  const nav = await getTranslations("nav");

  return (
    <>
      <PageHeader title={nav("tasks")} />
      <MyWorkView />
    </>
  );
}
