"use client";

import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Card } from "@/components/ui/card";
import { StatusChip } from "@/components/ui/status-chip";
import { useCatalog, useOperatorSession } from "./queries";

export function CatalogConsole() {
  const t = useTranslations("operator");
  const locale = useLocale();
  const { data: session } = useOperatorSession();
  const { data: catalog, isLoading } = useCatalog(session?.operatorId);

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="num font-mono text-caption text-muted-foreground">
          {t("consoleTitle")} / {t("navCatalog")}
        </div>
        <PageHeader title={t("catalogTitle")} subtitle={t("catalogSubtitle")} />
      </div>

      {isLoading || !catalog ? (
        <Card className="h-48 animate-pulse p-5" />
      ) : (
        <div className="space-y-4">
          {catalog.sections.map((section) => {
            const modules = catalog.modules.filter(
              (m) => m.sectionCode === section.code,
            );
            return (
              <Card key={section.code} className="space-y-3 p-5">
                <h2 className="text-h2 text-foreground">
                  {locale === "ar" ? section.nameAr : section.nameEn}
                </h2>
                <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
                  {modules.map((mod) => (
                    <div
                      key={mod.code}
                      className="space-y-1.5 rounded-md border border-border p-3"
                    >
                      <div className="flex items-center justify-between gap-2">
                        <span className="font-semibold text-foreground">
                          {locale === "ar" ? mod.nameAr : mod.nameEn}
                        </span>
                        <StatusChip tone="neutral">{mod.kind}</StatusChip>
                      </div>
                      <div className="num font-mono text-caption text-muted-foreground">
                        {mod.code}
                      </div>
                      {mod.dependsOn.length > 0 ? (
                        <div className="text-caption text-muted-foreground">
                          Depends on: {mod.dependsOn.join(", ")}
                        </div>
                      ) : null}
                    </div>
                  ))}
                </div>
              </Card>
            );
          })}
        </div>
      )}
    </div>
  );
}
