import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ReportingExceptionsList } from "@/features/reporting/exceptions-list";

export const instant = false;
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("reporting");
  return { title: t("title") };
}

export default async function ReportingExceptionsPage() {
  const t = await getTranslations("reporting");
  return (
    <>
      <PageHeader title={t("title")} subtitle={t("subtitle")} />
      <ReportingExceptionsList />
    </>
  );
}
