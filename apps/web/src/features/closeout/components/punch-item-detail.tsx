"use client";

import { useTranslations } from "next-intl";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { PageHeader } from "@/components/shell/page-header";
import { formatDateValue } from "@/lib/format";
import { usePunchItem } from "../queries";

function label(value: string | null | undefined): string {
  if (!value) return "—";
  return value.replaceAll("_", " ");
}

export function PunchItemDetailView({ id }: { id: string }) {
  const t = useTranslations("closeout");
  const { data, isLoading, isError } = usePunchItem(id);

  if (isLoading) {
    return <p className="text-caption text-muted-foreground">{t("loading")}</p>;
  }
  if (isError || !data) {
    return <EmptyState title={t("punchItemTitle")} description={t("punchItemNotFound")} />;
  }

  const rows: Array<[string, string]> = [
    [t("punchNo"), data.punchNo],
    [t("titleLabel"), data.title],
    [t("description"), data.description ?? "—"],
    [t("severity"), label(data.severity)],
    [t("critical"), data.isCritical ? t("yes") : t("no")],
    [t("phase"), label(data.phase)],
    [t("status"), label(data.status)],
    [t("closureKind"), label(data.closureKind)],
    [t("closedAt"), data.closedAt ? formatDateValue(data.closedAt) : "—"],
  ];

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title={t("punchItemTitle")} subtitle={t("punchItemSubtitle")} />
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
