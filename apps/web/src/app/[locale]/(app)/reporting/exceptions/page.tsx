import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { PageHeader } from "@/components/shell/page-header";
import { ReportingExceptionsList } from "@/features/reporting/exceptions-list";

export const instant = false;
export const metadata: Metadata = { title: "Reporting Exceptions" };

export default async function ReportingExceptionsPage() {
  const t = await getTranslations("reporting");
  return (
    <>
      <PageHeader title={t("title")} subtitle={t("subtitle")} />
      <ReportingExceptionsList />
    </>
  );
}
