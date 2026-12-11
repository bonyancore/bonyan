"use client";

import { useMemo, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Input } from "@/components/ui/field";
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
  const [search, setSearch] = useState("");

  const sections = useMemo(() => {
    const query = search.trim().toLowerCase();
    const matches = (code: string, nameAr: string, nameEn: string) =>
      !query ||
      code.toLowerCase().includes(query) ||
      nameAr.toLowerCase().includes(query) ||
      nameEn.toLowerCase().includes(query);

    return (catalog?.sections ?? [])
      .map((section) => ({
        section,
        modules: (catalog?.modules ?? []).filter(
          (mod) =>
            mod.sectionCode === section.code && matches(mod.code, mod.nameAr, mod.nameEn),
        ),
      }))
      .filter(
        (group) =>
          matches(group.section.code, group.section.nameAr, group.section.nameEn) ||
          group.modules.length > 0,
      );
  }, [catalog, search]);

  const total = sections.reduce((count, group) => count + group.modules.length, 0);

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
          title={t("loadErrorTitle")}
          action={<OperatorRetryButton error={error} onRetry={() => refetch()} />}
        >
          {tErrors(resolveErrorKey(error))}
        </InfoBanner>
      ) : isLoading || !catalog ? (
        <Card className="h-48 animate-pulse p-5" />
      ) : (
        <>
          <Input
            aria-label={t("catalogSearchPlaceholder")}
            placeholder={t("catalogSearchPlaceholder")}
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            className="max-w-sm"
          />
          {total === 0 ? (
            <EmptyState title={t("catalogEmptySearch")} />
          ) : (
            <div className="space-y-4">
              {sections.map(({ section, modules }) => (
                <Card key={section.code} className="space-y-3 p-5">
                  <div className="flex flex-wrap items-baseline justify-between gap-2">
                    <h2 className="text-h2 text-foreground">
                      {locale === "ar" ? section.nameAr : section.nameEn}
                    </h2>
                    <span className="num font-mono text-caption text-muted-foreground">
                      {section.code}
                    </span>
                  </div>
                  {modules.length === 0 ? (
                    <p className="text-caption text-muted-foreground">{t("catalogEmptySearch")}</p>
                  ) : (
                    <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
                      {modules.map((module) => (
                        <div key={module.code} className="space-y-1.5 rounded-md border border-border p-3">
                          <div className="flex items-center justify-between gap-2">
                            <span className="font-semibold text-foreground">
                              {locale === "ar" ? module.nameAr : module.nameEn}
                            </span>
                            <StatusChip tone="neutral">{module.kind}</StatusChip>
                          </div>
                          <div className="num font-mono text-caption text-muted-foreground">
                            {module.code}
                          </div>
                          {module.dependsOn.length > 0 ? (
                            <div className="text-caption text-muted-foreground">
                              {t("catalogDependsOn")}: {module.dependsOn.join(", ")}
                            </div>
                          ) : null}
                          {module.features.length > 0 ? (
                            <div className="flex flex-wrap gap-1">
                              {module.features.map((feature) => (
                                <StatusChip key={feature} tone="info">
                                  {feature}
                                </StatusChip>
                              ))}
                            </div>
                          ) : null}
                        </div>
                      ))}
                    </div>
                  )}
                </Card>
              ))}
            </div>
          )}
        </>
      )}
    </div>
  );
}
