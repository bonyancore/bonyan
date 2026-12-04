"use client";

import dynamic from "next/dynamic";
import { useEffect, useState, useSyncExternalStore } from "react";
import { AnimatePresence, motion } from "motion/react";
import { formatLocaleDigits } from "@/content";
import type { LandingContent } from "@/content/landing.types";
import type { Locale } from "@/i18n/locales";
import { CONNECT_ALERT_DAY, SITE_EVENTS, WORK_PACKAGES, floorProgress, isFloorLeaking } from "@/lib/site-clock/model";
import { useSiteClockStore } from "@/lib/site-clock/store";
import { ClockBar } from "./ClockBar";
import { DecisionCard } from "./DecisionCard";
import { FloorCard } from "./FloorCard";
import { Kpis } from "./Kpis";
import { LayerToolbar } from "./LayerToolbar";
import { SCurve } from "./SCurve";
import { SiteFeed } from "./SiteFeed";

const TowerCanvas = dynamic(() => import("./TowerCanvas"), {
  ssr: false,
  loading: () => (
    <div className="grid flex-1 place-items-center font-mono text-xs text-[var(--cc-ink-2)]">
      3D…
    </div>
  ),
});

interface HeroRoomProps {
  locale: Locale;
  content: LandingContent["hero"];
}

function subscribeReducedMotion(callback: () => void) {
  const mq = window.matchMedia("(prefers-reduced-motion: reduce)");
  mq.addEventListener("change", callback);
  return () => mq.removeEventListener("change", callback);
}

function getReducedMotionSnapshot() {
  return window.matchMedia("(prefers-reduced-motion: reduce)").matches;
}

export function HeroRoom({ locale, content }: HeroRoomProps) {
  const reducedMotion = useSyncExternalStore(
    subscribeReducedMotion,
    getReducedMotionSnapshot,
    () => false,
  );
  const [rightTab, setRightTab] = useState<"curve" | "feed">("curve");

  const selectedFloor = useSiteClockStore((s) => s.selectedFloor);
  const selectFloor = useSiteClockStore((s) => s.selectFloor);
  const day = useSiteClockStore((s) => s.day);
  const decision = useSiteClockStore((s) => s.decision);

  useEffect(() => {
    let rafId = 0;
    let lastTime = performance.now();

    const loop = (now: number) => {
      const dt = Math.min(0.05, (now - lastTime) / 1000);
      lastTime = now;
      useSiteClockStore.getState().tick(dt);
      rafId = requestAnimationFrame(loop);
    };
    rafId = requestAnimationFrame(loop);

    let autoplayTimer: ReturnType<typeof setTimeout> | undefined;
    if (!window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
      autoplayTimer = setTimeout(() => {
        const state = useSiteClockStore.getState();
        if (state.day === 0) {
          state.setPlaying(true);
        }
      }, 900);
    }

    return () => {
      cancelAnimationFrame(rafId);
      if (autoplayTimer) clearTimeout(autoplayTimer);
    };
  }, []);

  const selectedLabel =
    selectedFloor >= 0
      ? `${formatLocaleDigits(selectedFloor + 1, locale)} · ${content.packages[selectedFloor]}`
      : "";

  const feedCount = SITE_EVENTS.filter((e) => day >= e.day).length;
  const alertPending = day >= CONNECT_ALERT_DAY && !decision;

  return (
    <section className="mx-auto max-w-[1320px] px-[clamp(14px,3vw,40px)]">
      <motion.div
        initial={reducedMotion ? false : { opacity: 0, y: 10 }}
        animate={{ opacity: 1, y: 0 }}
        transition={{ duration: 0.45, ease: [0.22, 1, 0.36, 1] }}
      >
        <div className="mt-4 flex flex-wrap items-center gap-3">
          <span className="inline-block rounded-[3px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] px-2 py-0.5 font-mono text-[0.72rem] font-medium text-[var(--cc-ink-2)]">
            {content.sampleBadge}
          </span>
        </div>

        <h1
          className={`mt-2.5 mb-2.5 max-w-[16em] text-[clamp(2.25rem,4.8vw,4.1rem)] font-extrabold tracking-tight text-[var(--cc-ink)] ${
            locale === "ar" ? "leading-[1.25]" : "leading-[1.03]"
          }`}
        >
          {content.h1}
        </h1>

        <p className="mt-0 mb-5 max-w-[44em] text-[1.02rem] text-[var(--cc-ink-2)]">
          {content.sub}
        </p>
      </motion.div>

      {/* Spacious 2-column control room */}
      <div className="grid grid-cols-1 gap-3.5 lg:grid-cols-[1.05fr_1.15fr]">
        {/* Left: 3D Tower Stage */}
        <div className="relative flex min-h-[500px] flex-col overflow-hidden rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] lg:min-h-[540px]">
          <div className="flex items-center justify-between gap-2.5 border-b border-[var(--cc-rule)] px-3.5 py-2.5">
            <b className="text-[0.92rem] font-semibold text-[var(--cc-ink)]">
              {content.towerTitle}
            </b>
            <span className="font-mono text-[0.75rem] font-medium text-[var(--cc-ink-2)]">
              {selectedLabel}
            </span>
          </div>

          <LayerToolbar content={content.layers} />
          <TowerCanvas content={content} reducedMotion={reducedMotion} />
          <FloorCard locale={locale} content={content} />

          <div className="flex flex-wrap items-center justify-between gap-2 border-t border-[var(--cc-rule)] bg-[var(--cc-paper)]/60 px-3 py-1.5">
            <div className="flex items-center gap-1" role="group" aria-label={content.towerTitle}>
              {WORK_PACKAGES.map((pkg, idx) => {
                const active = selectedFloor === idx;
                const built = floorProgress(day, idx) > 0.01;
                const leaking = isFloorLeaking(day, idx, decision);
                return (
                  <button
                    key={pkg.id}
                    type="button"
                    aria-pressed={active}
                    title={content.packages[idx]}
                    onClick={() => selectFloor(idx)}
                    className={`grid size-6 place-items-center rounded-[3px] border font-mono text-[0.7rem] font-semibold transition-colors ${
                      active
                        ? "border-[var(--cc-ink)] bg-[var(--cc-ink)] text-[var(--cc-paper)]"
                        : leaking
                          ? "border-[var(--cc-signal)] bg-[var(--cc-signal)]/15 text-[var(--cc-signal-text)]"
                          : built
                            ? "border-[var(--cc-steel)]/50 bg-[var(--cc-surface)] text-[var(--cc-ink)]"
                            : "border-[var(--cc-rule)] bg-transparent text-[var(--cc-ink-2)]"
                    }`}
                  >
                    {formatLocaleDigits(idx + 1, locale)}
                  </button>
                );
              })}
            </div>
            <span className="font-mono text-[0.7rem] text-[var(--cc-ink-2)]">
              {content.dragHint}
            </span>
          </div>
        </div>

        {/* Right: Tabbed Cost S-Curve / Site Feed + KPIs + Decision Card */}
        <div className="flex flex-col overflow-hidden rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)]">
          <div className="flex flex-wrap items-center justify-between gap-2 border-b border-[var(--cc-rule)] px-3.5 py-2">
            <div
              role="tablist"
              aria-label={content.scurveTitle}
              className="flex items-center gap-1 rounded-[5px] bg-[var(--cc-paper-2)] p-0.5"
            >
              <button
                type="button"
                role="tab"
                aria-selected={rightTab === "curve"}
                onClick={() => setRightTab("curve")}
                className={`rounded-[4px] px-3 py-1 text-[0.82rem] font-semibold transition-colors ${
                  rightTab === "curve"
                    ? "bg-[var(--cc-surface)] text-[var(--cc-ink)]"
                    : "text-[var(--cc-ink-2)] hover:text-[var(--cc-ink)]"
                }`}
              >
                {content.scurveTitle}
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={rightTab === "feed"}
                onClick={() => setRightTab("feed")}
                className={`inline-flex items-center gap-1.5 rounded-[4px] px-3 py-1 text-[0.82rem] font-semibold transition-colors ${
                  rightTab === "feed"
                    ? "bg-[var(--cc-surface)] text-[var(--cc-ink)]"
                    : "text-[var(--cc-ink-2)] hover:text-[var(--cc-ink)]"
                }`}
              >
                <span>{content.feedTitle}</span>
                <span className="rounded-[3px] bg-[var(--cc-paper)] px-1.5 py-0 font-mono text-[0.72rem] text-[var(--cc-ink-2)]">
                  {formatLocaleDigits(feedCount, locale)}
                </span>
                {alertPending && (
                  <span
                    aria-hidden
                    className="inline-block size-2 rounded-full bg-[var(--cc-signal)]"
                  />
                )}
              </button>
            </div>

            <span className="font-mono text-[0.75rem] font-medium text-[var(--cc-ink-2)]">
              {content.dayLabel} {formatLocaleDigits(Math.floor(day), locale)}
            </span>
          </div>

          <div className="relative flex flex-1 flex-col justify-center">
            <AnimatePresence mode="wait" initial={false}>
              {rightTab === "curve" ? (
                <motion.div
                  key="curve"
                  initial={reducedMotion ? false : { opacity: 0, y: 4 }}
                  animate={{ opacity: 1, y: 0 }}
                  exit={reducedMotion ? undefined : { opacity: 0, y: -4 }}
                  transition={{ duration: 0.18 }}
                  className="px-1 pt-2"
                >
                  <SCurve content={content} />
                </motion.div>
              ) : (
                <motion.div
                  key="feed"
                  initial={reducedMotion ? false : { opacity: 0, y: 4 }}
                  animate={{ opacity: 1, y: 0 }}
                  exit={reducedMotion ? undefined : { opacity: 0, y: -4 }}
                  transition={{ duration: 0.18 }}
                  className="flex flex-1 flex-col"
                >
                  <SiteFeed locale={locale} content={content} />
                </motion.div>
              )}
            </AnimatePresence>
          </div>

          <Kpis locale={locale} content={content.kpis} />
          <DecisionCard content={content.decision} />
        </div>
      </div>

      <ClockBar locale={locale} hero={content} />
    </section>
  );
}
