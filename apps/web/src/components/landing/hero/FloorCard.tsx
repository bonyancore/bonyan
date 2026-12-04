"use client";

import { AnimatePresence, motion } from "motion/react";
import { formatLocaleDigits, formatNumber } from "@/content";
import type { LandingContent } from "@/content/landing.types";
import type { Locale } from "@/i18n/locales";
import {
  WORK_PACKAGES,
  floorProgress,
  floorSpendK,
  isFloorLeaking,
} from "@/lib/site-clock/model";
import { useSiteClockStore } from "@/lib/site-clock/store";

interface FloorCardProps {
  locale: Locale;
  content: LandingContent["hero"];
}

export function FloorCard({ locale, content }: FloorCardProps) {
  const day = useSiteClockStore((s) => s.day);
  const decision = useSiteClockStore((s) => s.decision);
  const selectedFloor = useSiteClockStore((s) => s.selectedFloor);

  const visible = selectedFloor >= 0 && selectedFloor < WORK_PACKAGES.length;
  const pkg = visible ? WORK_PACKAGES[selectedFloor] : WORK_PACKAGES[0];
  const f = visible ? floorProgress(day, selectedFloor) : 0;
  const leaking = visible ? isFloorLeaking(day, selectedFloor, decision) : false;
  const spendK = visible ? floorSpendK(day, selectedFloor, decision) : 0;
  const pct = Math.round(f * 100);
  const spendPct = Math.min(99, Math.round((spendK / pkg.budgetK) * 100));
  const name = visible ? (content.packages[selectedFloor] ?? "") : "";

  const statusColor = leaking
    ? "var(--cc-warn)"
    : f > 0.98
      ? "var(--cc-ok)"
      : "var(--cc-steel)";
  const statusText = leaking
    ? content.status.spendAhead
    : f > 0.98
      ? content.status.done
      : content.status.inProgress;

  return (
    <AnimatePresence>
      {visible && (
        <motion.div
          key={selectedFloor}
          initial={{ opacity: 0, y: 8 }}
          animate={{ opacity: 1, y: 0 }}
          exit={{ opacity: 0, y: 8 }}
          transition={{ duration: 0.2, ease: [0.22, 1, 0.36, 1] }}
          className="absolute inset-x-2.5 bottom-11 z-10 rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] px-3 py-2.5 text-[0.84rem]"
        >
          <div className="flex flex-wrap items-center gap-2">
            <b>
              {formatLocaleDigits(selectedFloor + 1, locale)} · {name}
            </b>
            <span
              className="inline-block rounded-[3px] border border-current px-1.5 text-[0.72rem] font-semibold"
              style={{ color: statusColor }}
            >
              {statusText}
            </span>
          </div>

          <div className="relative my-2 h-2 bg-[var(--cc-paper-2)]">
            <div
              className="h-full bg-[var(--cc-steel)] transition-[width] duration-200"
              style={{ width: `${pct}%` }}
            />
            <span
              aria-hidden
              className="absolute -top-[3px] -bottom-[3px] w-[3px] bg-[var(--cc-signal)]"
              style={{ insetInlineStart: `${spendPct}%` }}
            />
          </div>

          <div className="flex flex-wrap gap-x-3.5 gap-y-1 font-mono text-[0.74rem] font-medium text-[var(--cc-ink-2)]">
            <span>
              {content.floorLabels.budget}{" "}
              {formatLocaleDigits(formatNumber(pkg.budgetK), locale)}k
            </span>
            <span>
              {content.floorLabels.spent}{" "}
              {formatLocaleDigits(formatNumber(spendK), locale)}k
            </span>
            <span>
              {content.floorLabels.progress}{" "}
              {formatLocaleDigits(pct, locale)}%
            </span>
          </div>
        </motion.div>
      )}
    </AnimatePresence>
  );
}
