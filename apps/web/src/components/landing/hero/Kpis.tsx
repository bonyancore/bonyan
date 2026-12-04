"use client";

import { formatLocaleDigits } from "@/content";
import type { LandingContent } from "@/content/landing.types";
import type { Locale } from "@/i18n/locales";
import {
  TODAY_FOUND_DAY,
  actualConnect,
  formatMillions,
  leak,
  progress,
  stopDayForDecision,
} from "@/lib/site-clock/model";
import { useSiteClockStore } from "@/lib/site-clock/store";

interface KpisProps {
  locale: Locale;
  content: LandingContent["hero"]["kpis"];
}

export function Kpis({ locale, content }: KpisProps) {
  const day = useSiteClockStore((s) => s.day);
  const decision = useSiteClockStore((s) => s.decision);

  const pct = `${formatLocaleDigits(Math.round(progress(day) * 100), locale)}%`;
  const spent = formatLocaleDigits(
    formatMillions(actualConnect(day, decision)),
    locale,
  );
  const leakConnect = formatLocaleDigits(
    formatMillions(leak(day, stopDayForDecision(decision))),
    locale,
  );
  const leakToday =
    day >= TODAY_FOUND_DAY
      ? formatLocaleDigits(
          formatMillions(leak(day, TODAY_FOUND_DAY)),
          locale,
        )
      : content.unseen;

  const items = [
    { label: content.progress, value: pct, color: undefined },
    { label: content.spent, value: spent, color: undefined },
    {
      label: content.leakConnect,
      value: leakConnect,
      color: "var(--cc-signal-text)",
    },
    { label: content.leakToday, value: leakToday, color: "var(--cc-crit)" },
  ];

  return (
    <div className="mt-auto grid grid-cols-2 border-t border-[var(--cc-rule)] sm:grid-cols-4">
      {items.map((item, idx) => (
        <div
          key={item.label}
          className={`px-3 py-2.5 ${idx < items.length - 1 ? "border-e border-[var(--cc-rule)]" : ""}`}
        >
          <small className="block min-h-[2em] text-[0.74rem] leading-tight text-[var(--cc-ink-2)]">
            {item.label}
          </small>
          <b
            className="block text-start font-mono text-[1.1rem] font-medium"
            style={{
              direction: "ltr",
              color: item.color ?? "var(--cc-ink)",
            }}
          >
            {item.value}
          </b>
        </div>
      ))}
    </div>
  );
}
