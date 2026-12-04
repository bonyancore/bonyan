"use client";

import { formatLocaleDigits } from "@/content";
import type { LandingContent } from "@/content/landing.types";
import type { Locale } from "@/i18n/locales";
import {
  CONNECT_ALERT_DAY,
  LEAK_START_DAY,
  PROJECT_DAYS,
  SITE_EVENTS,
  TODAY_FOUND_DAY,
} from "@/lib/site-clock/model";
import { useSiteClockStore } from "@/lib/site-clock/store";

interface ClockBarProps {
  locale: Locale;
  hero: LandingContent["hero"];
}

export function ClockBar({ locale, hero }: ClockBarProps) {
  const day = useSiteClockStore((s) => s.day);
  const playing = useSiteClockStore((s) => s.playing);
  const setDay = useSiteClockStore((s) => s.setDay);
  const togglePlay = useSiteClockStore((s) => s.togglePlay);

  const playLabel = playing
    ? hero.clock.pause
    : day >= PROJECT_DAYS
      ? hero.clock.restart
      : hero.clock.play;
  const playGlyph = playing ? "❚❚" : day >= PROJECT_DAYS ? "↻" : "▶";

  const milestones = [
    { day: LEAK_START_DAY, label: hero.clock.milestones.day30, tone: "var(--cc-ink-2)" },
    { day: CONNECT_ALERT_DAY, label: hero.clock.milestones.day36, tone: "var(--cc-steel)" },
    { day: TODAY_FOUND_DAY, label: hero.clock.milestones.day66, tone: "var(--cc-crit)" },
  ];

  return (
    <div
      className="mt-3.5 rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] px-4 py-3"
      style={{ direction: "ltr" }}
    >
      <div className="flex items-center gap-3.5">
        <button
          type="button"
          onClick={togglePlay}
          aria-label={playLabel}
          className="grid size-11 shrink-0 place-items-center rounded-full border-2 border-[var(--cc-ink)] bg-[var(--cc-signal)] font-bold text-[var(--cc-on-signal)] transition-transform active:scale-95"
        >
          {playGlyph}
        </button>

        <div className="relative flex-1">
          <input
            type="range"
            min={0}
            max={PROJECT_DAYS}
            step={0.1}
            value={day}
            onChange={(e) => setDay(Number(e.target.value))}
            aria-label={hero.clock.scrubLabel}
            className="m-0 h-[26px] w-full accent-[var(--cc-signal-text)]"
          />
          <div className="relative h-3.5" aria-hidden>
            {SITE_EVENTS.map((ev) => (
              <span
                key={ev.code}
                className="absolute top-0 w-0.5 -translate-x-px"
                style={{
                  left: `${(ev.day / PROJECT_DAYS) * 100}%`,
                  height: ev.kind === "normal" ? "12px" : "14px",
                  backgroundColor:
                    ev.kind === "alert"
                      ? "var(--cc-steel)"
                      : ev.kind === "review"
                        ? "var(--cc-crit)"
                        : "var(--cc-ink-2)",
                }}
              />
            ))}
          </div>
        </div>

        <output className="min-w-[6.5em] text-end font-mono text-base font-medium text-[var(--cc-ink)]">
          {hero.dayLabel} {formatLocaleDigits(Math.floor(day), locale)}
        </output>
      </div>

      <div className="mt-2 flex flex-wrap items-center gap-2 border-t border-[var(--cc-rule)] pt-2">
        {milestones.map((m) => {
          const active = Math.abs(day - m.day) < 1;
          return (
            <button
              key={m.day}
              type="button"
              onClick={() => setDay(m.day)}
              className={`rounded-[4px] border px-2.5 py-0.5 font-mono text-[0.72rem] font-medium transition-colors ${
                active
                  ? "border-[var(--cc-ink)] bg-[var(--cc-paper-2)] text-[var(--cc-ink)]"
                  : "border-[var(--cc-rule)] bg-transparent text-[var(--cc-ink-2)] hover:border-[var(--cc-ink-2)] hover:text-[var(--cc-ink)]"
              }`}
            >
              <span
                aria-hidden
                className="me-1.5 inline-block size-1.5 rounded-full align-middle"
                style={{ backgroundColor: m.tone }}
              />
              {m.label}
            </button>
          );
        })}
      </div>
    </div>
  );
}
