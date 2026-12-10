"use client";

import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { resolveErrorKey } from "@/lib/api/errors";
import { useCatalog, useOperatorSession } from "./queries";
import { OperatorRetryButton } from "./retry-button";

export function CatalogConsole() {
  const t = useTranslations("operator");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const { data: session } = useOperatorSession();
  const { data: catalog, isLoading, isError, error, refetch } = useCatalog(session?.operatorId);

  return (
    <div className="space-y-6">
      <div className="space-y-1">
        <div className="num font-mono text-caption text-muted-foreground">
          {t("consoleTitle")} / {t("navCatalog")}
        </div>
        <PageHeader title={t("catalogTitle")} subtitle={t("catalogSubtitle")} />
      </div>

      {isError ? (
        <InfoBanner
          tone="danger"
          action={<OperatorRetryButton error={error} onRetry={() => refetch()} />}
        >
          {tErrors(resolveErrorKey(error))}
        </InfoBanner>
      ) : isLoading || !catalog ? (
        <Card className="h-48 animate-pulse p-5" />
      ) : catalog.sections.length === 0 ? (
        <EmptyState title={t("emptyCatalog")} />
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
                          {mod.dependsOn.join(", ")}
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
