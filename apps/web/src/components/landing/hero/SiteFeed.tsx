"use client";

import { formatLocaleDigits } from "@/content";
import type { LandingContent } from "@/content/landing.types";
import type { Locale } from "@/i18n/locales";
import { SITE_EVENTS } from "@/lib/site-clock/model";
import { useSiteClockStore } from "@/lib/site-clock/store";

interface SiteFeedProps {
  locale: Locale;
  content: LandingContent["hero"];
}

export function SiteFeed({ locale, content }: SiteFeedProps) {
  const day = useSiteClockStore((s) => s.day);
  const decision = useSiteClockStore((s) => s.decision);

  const visible = SITE_EVENTS.filter((e) => day >= e.day).slice().reverse();

  return (
    <ol className="m-0 max-h-[330px] flex-1 list-none overflow-auto p-0">
      {visible.map((ev) => {
        let chipColor = "var(--cc-ok)";
        let chipText = content.status.done;

        if (ev.kind === "review") {
          chipColor = "var(--cc-crit)";
          chipText = content.status.todaysWay;
        } else if (ev.kind === "alert") {
          if (decision) {
            chipColor = "var(--cc-ok)";
            chipText = content.status.done;
          } else {
            chipColor = "var(--cc-warn)";
            chipText = content.status.waiting;
          }
        }

        return (
          <li
            key={ev.code}
            className="border-b border-[var(--cc-rule)] px-3.5 py-2.5 text-[0.9rem] leading-snug"
          >
            <i className="me-2 font-mono text-[0.72rem] font-medium not-italic text-[var(--cc-ink-2)]">
              {content.dayLabel} {formatLocaleDigits(ev.day, locale)}
            </i>
            <b className="font-mono text-[0.78rem] font-medium">{ev.code}</b>
            <p className="my-1 text-[var(--cc-ink)]">
              {content.events[ev.code]}
            </p>
            <span
              className="inline-block rounded-[3px] border border-current px-1.5 text-[0.72rem] font-semibold"
              style={{ color: chipColor }}
            >
              {chipText}
            </span>
          </li>
        );
      })}
    </ol>
  );
}
