"use client";

import { useEffect, useRef, useState } from "react";
import { Lock } from "lucide-react";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Input, Switch } from "@/components/ui/field";
import { MatrixTable, type MatrixColumn, type MatrixRow } from "@/components/ui/matrix-table";
import { StatusChip } from "@/components/ui/status-chip";
import { useToast } from "@/components/ui/toast";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  CHANNELS_WHATSAPP_ENABLED,
  NOTIFICATION_CATEGORIES,
  type NotificationCategoryConfig,
} from "./notification-categories";
import {
  useNotificationPreferences,
  useUpdateNotificationPreference,
} from "./queries";

type MatrixColKey = "inApp" | "email" | "whatsapp" | "dailyDigest";

export function PreferencesMatrix() {
  const t = useTranslations("notifications");
  const tErrors = useTranslations("errors");
  const { push } = useToast();
  const { data: preferences = [] } = useNotificationPreferences();
  const updatePref = useUpdateNotificationPreference();

  const [quietFrom, setQuietFrom] = useState(
    () => preferences.find((p) => p.quietHoursFrom)?.quietHoursFrom ?? "22:00",
  );
  const [quietTo, setQuietTo] = useState(
    () => preferences.find((p) => p.quietHoursTo)?.quietHoursTo ?? "07:00",
  );

  useEffect(() => {
    const from = preferences.find((p) => p.quietHoursFrom)?.quietHoursFrom;
    const to = preferences.find((p) => p.quietHoursTo)?.quietHoursTo;
    if (from) setQuietFrom(from);
    if (to) setQuietTo(to);
  }, [preferences]);

  const timersRef = useRef<Record<string, ReturnType<typeof setTimeout>>>({});

  const findPref = (category: string, channel: string) =>
    preferences.find((p) => p.category === category && p.channel === channel);

  const [savingQuiet, setSavingQuiet] = useState(false);
  const saveQuietHours = async () => {
    setSavingQuiet(true);
    try {
      for (const cat of NOTIFICATION_CATEGORIES) {
        for (const channel of ["in_app", "email"] as const) {
          const pref = findPref(cat.code, channel);
          const enabled =
            channel === "in_app"
              ? cat.mandatory
                ? true
                : (pref?.enabled ?? true)
              : (pref?.enabled ?? false);
          const digestMode =
            channel === "email"
              ? pref?.digestMode === "daily"
                ? "daily"
                : enabled
                  ? "immediate"
                  : "off"
              : "immediate";
          await updatePref.mutateAsync({
            category: cat.code,
            channel,
            enabled,
            digestMode,
            quietHoursFrom: quietFrom || null,
            quietHoursTo: quietTo || null,
          });
        }
      }
      push(t("quietHoursSaved"), "ok");
    } catch (err) {
      push(tErrors(resolveErrorKey(err)), "danger");
    } finally {
      setSavingQuiet(false);
    }
  };

  const scheduleUpdate = (
    category: string,
    channel: "in_app" | "email",
    enabled: boolean,
    digestMode: "immediate" | "daily" | "off",
  ) => {
    const key = `${category}:${channel}`;
    if (timersRef.current[key]) {
      clearTimeout(timersRef.current[key]);
    }
    timersRef.current[key] = setTimeout(async () => {
      try {
        await updatePref.mutateAsync({
          category,
          channel,
          enabled,
          digestMode,
          quietHoursFrom: quietFrom || null,
          quietHoursTo: quietTo || null,
        });
      } catch (err) {
        push(tErrors(resolveErrorKey(err)), "danger");
      }
    }, 150);
  };

  const columns: MatrixColumn<MatrixColKey>[] = [
    { key: "inApp", label: t("colInApp") },
    { key: "email", label: t("colEmail") },
    { key: "whatsapp", label: t("colWhatsapp") },
    { key: "dailyDigest", label: t("colDailyDigest") },
  ];

  const rows: MatrixRow<NotificationCategoryConfig, MatrixColKey>[] =
    NOTIFICATION_CATEGORIES.map((cat) => {
      const catLabel = t(`categories.${cat.labelKey}` as "categories.approval");
      const inAppPref = findPref(cat.code, "in_app");
      const emailPref = findPref(cat.code, "email");

      const inAppChecked = cat.mandatory ? true : (inAppPref?.enabled ?? true);
      const emailImmediate =
        Boolean(emailPref?.enabled) && emailPref?.digestMode === "immediate";
      const emailDaily =
        Boolean(emailPref?.enabled) && emailPref?.digestMode === "daily";

      return {
        id: cat.code,
        data: cat,
        label: (
          <span className="inline-flex items-center gap-1.5">
            <span>{catLabel}</span>
            {cat.mandatory ? (
              <span title={t("mandatoryTooltip")} className="text-muted-foreground">
                <Lock className="size-3.5" aria-hidden />
              </span>
            ) : null}
          </span>
        ),
        cells: {
          inApp: (
            <div className="flex justify-center">
              <Switch
                checked={inAppChecked}
                disabled={cat.mandatory}
                label={`${catLabel} — ${t("colInApp")}`}
                onCheckedChange={(checked) =>
                  scheduleUpdate(cat.code, "in_app", checked, "immediate")
                }
              />
            </div>
          ),
          email: (
            <div className="flex justify-center">
              <Switch
                checked={emailImmediate}
                label={`${catLabel} — ${t("colEmail")}`}
                onCheckedChange={(checked) =>
                  scheduleUpdate(
                    cat.code,
                    "email",
                    checked,
                    checked ? "immediate" : "off",
                  )
                }
              />
            </div>
          ),
          whatsapp: CHANNELS_WHATSAPP_ENABLED ? (
            <div className="flex justify-center">
              <Switch checked={false} onCheckedChange={() => undefined} label={`${catLabel} — ${t("colWhatsapp")}`} />
            </div>
          ) : (
            <div className="flex items-center justify-center gap-1.5">
              <StatusChip tone="neutral">{t("soon")}</StatusChip>
            </div>
          ),
          dailyDigest: (
            <div className="flex justify-center">
              <Switch
                checked={emailDaily}
                disabled={cat.mandatory}
                label={`${catLabel} — ${t("colDailyDigest")}`}
                onCheckedChange={(checked) =>
                  scheduleUpdate(
                    cat.code,
                    "email",
                    checked,
                    checked ? "daily" : "off",
                  )
                }
              />
            </div>
          ),
        },
      };
    });

  return (
    <Card className="space-y-4 p-5">
      <div>
        <h2 className="text-h2 text-foreground">{t("preferencesTitle")}</h2>
        <p className="mt-1 text-caption text-muted-foreground">{t("digestFootnote")}</p>
      </div>

      <MatrixTable
        rowHeaderLabel={t("colEvent")}
        columns={columns}
        rows={rows}
        caption={t("preferencesTitle")}
      />

      <div className="flex flex-wrap items-center gap-4 border-t border-border pt-3">
        <span className="text-caption font-medium text-foreground">
          {t("quietHoursLabel")}
        </span>
        <label className="flex items-center gap-2 text-caption text-muted-foreground">
          <span>{t("quietFrom")}</span>
          <Input
            type="time"
            className="num h-8 w-32"
            value={quietFrom}
            onChange={(e) => setQuietFrom(e.target.value)}
          />
        </label>
        <label className="flex items-center gap-2 text-caption text-muted-foreground">
          <span>{t("quietTo")}</span>
          <Input
            type="time"
            className="num h-8 w-32"
            value={quietTo}
            onChange={(e) => setQuietTo(e.target.value)}
          />
        </label>
        <Button
          size="sm"
          variant="outline"
          onClick={() => void saveQuietHours()}
          disabled={savingQuiet}
        >
          {savingQuiet ? t("saving") : t("save")}
        </Button>
      </div>
    </Card>
  );
}
