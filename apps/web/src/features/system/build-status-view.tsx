"use client";

import { useTranslations } from "next-intl";
import { PageHeader } from "@/components/shell/page-header";
import {
  FeatureStatus,
  SHOW_BUILD_STATUS,
} from "@/components/shell/feature-status";
import { Card } from "@/components/ui/card";
import { StatTile } from "@/components/ui/stat-tile";
import { routeRegistry, type RouteStatus } from "@/config/navigation";
import { Link } from "@/i18n/navigation";

export function BuildStatusView() {
  const t = useTranslations("buildStatus");
  const tNav = useTranslations("nav");

  if (!SHOW_BUILD_STATUS) {
    return (
      <Card className="p-8 text-caption text-muted-foreground">
        {t("hiddenDescription")}
      </Card>
    );
  }

  const counts = routeRegistry.reduce<Record<RouteStatus, number>>(
    (acc, node) => {
      acc[node.status] += 1;
      return acc;
    },
    { ready: 0, partial: 0, development: 0 },
  );

  return (
    <div className="flex flex-col gap-6">
      <PageHeader title={t("pageTitle")} subtitle={t("pageSubtitle")} />

      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <StatTile
          label={t("totalRoutes")}
          value={String(routeRegistry.length)}
        />
        <StatTile label={t("ready")} value={String(counts.ready)} />
        <StatTile label={t("partial")} value={String(counts.partial)} />
        <StatTile label={t("development")} value={String(counts.development)} />
      </div>

      <Card className="overflow-x-auto">
        <table className="w-full border-collapse text-start text-sm">
          <thead>
            <tr className="border-b-2 border-ink-900 text-overline text-ink-600">
              <th className="px-4 py-3 text-start font-medium">
                {t("colRoute")}
              </th>
              <th className="px-4 py-3 text-start font-medium">
                {t("colPath")}
              </th>
              <th className="px-4 py-3 text-start font-medium">
                {t("colStatus")}
              </th>
              <th className="px-4 py-3 text-start font-medium">
                {t("colMissing")}
              </th>
            </tr>
          </thead>
          <tbody>
            {routeRegistry.map((node) => {
              const key = node.labelKey as Parameters<typeof tNav>[0];
              const label = tNav.has(key) ? tNav(key) : node.labelKey;
              const isLinkable =
                !node.path.includes("[") && node.status !== "development";
              return (
                <tr key={node.id} className="border-b last:border-b-0">
                  <td className="px-4 py-3 font-medium">
                    {isLinkable ? (
                      <Link
                        href={node.path}
                        className="text-primary hover:underline"
                      >
                        {label}
                      </Link>
                    ) : (
                      label
                    )}
                  </td>
                  <td className="px-4 py-3">
                    <span className="num text-xs text-ink-700">
                      {node.path}
                    </span>
                  </td>
                  <td className="px-4 py-3">
                    <FeatureStatus status={node.status} />
                  </td>
                  <td className="px-4 py-3 text-caption text-ink-700">
                    {node.missing && node.missing.length > 0
                      ? node.missing.join(" · ")
                      : "—"}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </Card>
    </div>
  );
}
