"use client";

import { useTranslations } from "next-intl";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { PageHeader } from "@/components/shell/page-header";
import { formatCurrency, formatDateValue } from "@/lib/format";
import { useGuarantee } from "../queries";

function label(value: string | null | undefined): string {
  if (!value) return "—";
  return value.replaceAll("_", " ");
}

export function GuaranteeDetail({ id }: { id: string }) {
  const t = useTranslations("contracts");
  const { data, isLoading, isError } = useGuarantee(id);

  if (isLoading) {
    return <p className="text-caption text-muted-foreground">{t("loading")}</p>;
  }
  if (isError || !data) {
    return (
      <EmptyState title={t("guaranteeDetailTitle")} description={t("guaranteeNotFound")} />
    );
  }

  const rows: Array<[string, string]> = [
    [t("guaranteeNumber"), data.guaranteeNumber],
    [t("guaranteeType"), label(data.guaranteeType)],
    [t("status"), label(data.status)],
    [t("bankRef"), data.bankRef],
    [t("currency"), data.currency],
    [t("amount"), data.amount == null ? "—" : formatCurrency(data.amount, data.currency)],
    [t("currentAmount"), data.currentAmount == null ? "—" : formatCurrency(data.currentAmount, data.currency)],
    [t("issueDate"), formatDateValue(data.issueDate)],
    [t("expiryDate"), formatDateValue(data.expiryDate)],
    [t("releaseDate"), data.releaseDate ? formatDateValue(data.releaseDate) : "—"],
  ];

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title={t("guaranteeDetailTitle")} subtitle={t("guaranteeDetailSubtitle")} />
      <Card className="p-4">
        <dl className="grid gap-3 sm:grid-cols-2">
          {rows.map(([name, value]) => (
            <div key={name} className="flex flex-col gap-0.5">
              <dt className="text-caption text-muted-foreground">{name}</dt>
              <dd className="text-body">{value}</dd>
            </div>
          ))}
        </dl>
      </Card>
    </div>
  );
}
