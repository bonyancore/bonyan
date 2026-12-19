"use client";

import { useEffect, useState } from "react";
import { useTranslations } from "next-intl";
import { Clock, Globe, Settings2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { useToast } from "@/components/ui/toast";
import { PageHeader } from "@/components/shell/page-header";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useActiveProject } from "@/features/projects/active-project";
import { SiteNav } from "@/features/site-requests/components/site-nav";
import { resolveErrorKey } from "@/lib/api/errors";
import { usePlanningSettings, useUpdatePlanningSettings } from "../queries";

export function PlanningSettingsView() {
  const t = useTranslations("planningSettings");
  const tErrors = useTranslations("errors");
  const { activeProjectId } = useActiveProject();
  const { push } = useToast();

  const canView = useCan(PERMISSIONS.PLANNING_SCHEDULE_VIEW);
  const canManage = useCan(PERMISSIONS.PLANNING_SCHEDULE_MANAGE);

  const query = usePlanningSettings(activeProjectId ?? undefined);
  const mutation = useUpdatePlanningSettings(activeProjectId ?? undefined);

  const settings = query.data;
  const [timeZone, setTimeZone] = useState("");
  const [lockHour, setLockHour] = useState("10");
  const [allowOver100, setAllowOver100] = useState(false);
  const [syncedVersion, setSyncedVersion] = useState<number | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);

  useEffect(() => {
    if (settings && syncedVersion !== settings.rowVersion) {
      setTimeZone(settings.timeZone);
      setLockHour(String(settings.dailyReportLockHour));
      setAllowOver100(Boolean(settings.progressAllowOver100));
      setSyncedVersion(settings.rowVersion);
    }
  }, [settings, syncedVersion]);

  if (!canView) {
    return (
      <>
        <SiteNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <InfoBanner tone="danger">{t("permissionDenied")}</InfoBanner>
      </>
    );
  }

  if (!activeProjectId) {
    return (
      <>
        <SiteNav />
        <PageHeader title={t("title")} subtitle={t("subtitle")} />
        <EmptyState
          icon={<Settings2 className="h-6 w-6" />}
          title={t("noProjectTitle")}
          description={t("noProjectBody")}
        />
      </>
    );
  }

  const parsedHour = Number(lockHour);
  const hourValid = Number.isInteger(parsedHour) && parsedHour >= 0 && parsedHour <= 23;
  const zoneValid = timeZone.trim().length > 0;

  return (
    <>
      <SiteNav />
      <PageHeader title={t("title")} subtitle={t("subtitle")} />

      <div className="space-y-4">
        {actionError ? <InfoBanner tone="danger">{actionError}</InfoBanner> : null}

        {query.isLoading ? (
          <Card className="h-40 animate-pulse" />
        ) : query.isError ? (
          <InfoBanner tone="danger">{tErrors(resolveErrorKey(query.error))}</InfoBanner>
        ) : settings ? (
          <Card className="max-w-xl space-y-4 p-5">
            <p className="text-caption text-muted-foreground">{t("hint")}</p>
            <Field id="ps-timezone" label={t("timeZone")}>
              <div className="flex items-center gap-2">
                <Globe className="h-4 w-4 text-muted-foreground" aria-hidden />
                <Input
                  id="ps-timezone"
                  value={timeZone}
                  placeholder="Africa/Cairo"
                  disabled={!canManage}
                  onChange={(e) => setTimeZone(e.target.value)}
                />
              </div>
            </Field>
            <Field id="ps-lock-hour" label={t("lockHour")}>
              <div className="flex items-center gap-2">
                <Clock className="h-4 w-4 text-muted-foreground" aria-hidden />
                <Input
                  id="ps-lock-hour"
                  type="number"
                  min="0"
                  max="23"
                  step="1"
                  value={lockHour}
                  disabled={!canManage}
                  onChange={(e) => setLockHour(e.target.value)}
                />
              </div>
            </Field>
            <p className="text-caption text-muted-foreground">{t("lockHourHint")}</p>
            <label className="flex items-center gap-2 text-ui">
              <input
                type="checkbox"
                checked={allowOver100}
                disabled={!canManage}
                onChange={(e) => setAllowOver100(e.target.checked)}
              />
              {t("allowOver100")}
            </label>
            <p className="text-caption text-muted-foreground">{t("allowOver100Hint")}</p>
            {formError ? <InfoBanner tone="danger">{formError}</InfoBanner> : null}
            {canManage ? (
              <div className="flex justify-end">
                <Button
                  size="sm"
                  disabled={mutation.isPending}
                  onClick={() => {
                    setActionError(null);
                    setFormError(null);
                    if (!zoneValid) {
                      setFormError(t("timeZoneInvalid"));
                      return;
                    }
                    if (!hourValid) {
                      setFormError(t("lockHourInvalid"));
                      return;
                    }
                    mutation.mutate(
                      {
                        body: {
                          timeZone: timeZone.trim(),
                          dailyReportLockHour: parsedHour,
                          progressAllowOver100: allowOver100,
                        },
                        ifMatch: settings.rowVersion > 0 ? `"${settings.rowVersion}"` : undefined,
                      },
                      {
                        onSuccess: () => push(t("savedOk"), "ok"),
                        onError: (err) => setActionError(tErrors(resolveErrorKey(err))),
                      },
                    );
                  }}
                >
                  {t("save")}
                </Button>
              </div>
            ) : null}
          </Card>
        ) : null}
      </div>
    </>
  );
}
