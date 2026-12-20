"use client";

import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { AlertTriangle, FileText } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { useContract, useContractVersions } from "../queries";

export function ContractVersions({ id }: { id: string }) {
  const t = useTranslations("contracts");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user } = useAuth();
  const numerals = user?.numerals ?? null;
  const router = useRouter();
  const contractQuery = useContract(id);
  const versionsQuery = useContractVersions(id);

  if (contractQuery.isLoading || versionsQuery.isLoading) {
    return <Card className="h-40 animate-pulse" />;
  }
  if (contractQuery.isError || !contractQuery.data || versionsQuery.isError) {
    return (
      <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
        <div className="flex items-center gap-2 text-ui text-danger-900">
          <AlertTriangle className="h-4 w-4" />
          <span role="alert">{tErrors(resolveErrorKey(versionsQuery.error ?? contractQuery.error))}</span>
        </div>
      </Card>
    );
  }

  const contract = contractQuery.data;
  const versions = versionsQuery.data ?? [];

  return (
    <>
      <PageHeader
        title={t("contractVersionsTitle")}
        subtitle={contract.contractNumber}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: t("title"), href: "/contracts" },
          { label: contract.contractNumber, href: `/contracts/${contract.id}` },
          { label: t("contractVersionsTitle") },
        ]}
        actions={
          <Button size="sm" variant="outline" onClick={() => router.push(`/contracts/${contract.id}`)}>
            {t("backToContract")}
          </Button>
        }
      />

      {versions.length === 0 ? (
        <EmptyState icon={<FileText className="h-6 w-6" />} title={t("noVersions")} description={t("noVersionsBody")} />
      ) : (
        <Card className="overflow-hidden">
          <div className="overflow-x-auto">
            <table className="w-full min-w-[1100px] border-collapse text-ui">
              <thead>
                <tr className="border-b border-border text-start text-caption text-muted-foreground">
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("version")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("status")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("current")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("contractValue")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("effectiveStart")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("effectiveCompletion")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("changeReason")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("signedBy")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("signedAt")}</th>
                  <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("baseline")}</th>
                </tr>
              </thead>
              <tbody>
                {versions.map((version) => (
                  <tr key={version.id} className="border-b border-border last:border-0">
                    <td className="px-4 py-3 font-medium text-foreground">v{version.version}</td>
                    <td className="px-4 py-3 text-muted-foreground">{version.status}</td>
                    <td className="px-4 py-3 text-muted-foreground">{version.isCurrent ? t("current") : "—"}</td>
                    <td className="px-4 py-3 text-muted-foreground">{version.contractValue !== null ? formatCurrency(version.contractValue, contract.currency, { locale, numerals }) : "—"}</td>
                    <td className="px-4 py-3 text-muted-foreground">{formatDateValue(version.startDate, { locale, numerals, dateStyle: "short" })}</td>
                    <td className="px-4 py-3 text-muted-foreground">{formatDateValue(version.completionDate, { locale, numerals, dateStyle: "short" })}</td>
                    <td className="px-4 py-3 text-muted-foreground">{version.changeReason ?? "—"}</td>
                    <td className="px-4 py-3 text-muted-foreground">{version.signedBy ?? "—"}</td>
                    <td className="px-4 py-3 text-muted-foreground">{version.signedAt ? formatDateValue(version.signedAt, { locale, numerals, dateStyle: "short" }) : "—"}</td>
                    <td className="px-4 py-3 text-muted-foreground">{version.isCurrent ? t("currentBaseline") : t("historical")}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </Card>
      )}
    </>
  );
}