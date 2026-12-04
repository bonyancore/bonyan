"use client";

import { motion } from "motion/react";
import type { LandingContent } from "@/content/landing.types";
import { CONNECT_ALERT_DAY } from "@/lib/site-clock/model";
import { useSiteClockStore } from "@/lib/site-clock/store";

interface DecisionCardProps {
  content: LandingContent["hero"]["decision"];
}

export function DecisionCard({ content }: DecisionCardProps) {
  const day = useSiteClockStore((s) => s.day);
  const decision = useSiteClockStore((s) => s.decision);
  const decide = useSiteClockStore((s) => s.decide);

  const pending = day >= CONNECT_ALERT_DAY && !decision;

  return (
    <motion.div
      layout
      transition={{ duration: 0.2 }}
      aria-live="polite"
      className={`border-t border-[var(--cc-rule)] px-3.5 py-3 text-[0.9rem] ${
        pending
          ? "outline outline-3 -outline-offset-3 outline-[var(--cc-signal)]"
          : ""
      }`}
      style={
        pending
          ? {
              backgroundColor:
                "color-mix(in srgb, var(--cc-signal) 12%, var(--cc-surface))",
            }
          : undefined
      }
    >
      {pending ? (
        <>
          <p className="m-0 text-[var(--cc-ink)]">{content.prompt}</p>
          <div className="mt-2.5 flex flex-wrap gap-2">
            <button
              type="button"
              onClick={() => decide("approve")}
              className="rounded-[5px] border border-[var(--cc-signal)] bg-[var(--cc-signal)] px-3.5 py-1.5 text-sm font-semibold text-[var(--cc-on-signal)] transition-colors hover:border-[var(--cc-ink)]"
            >
              {content.approve}
            </button>
            <button
              type="button"
              onClick={() => decide("keep")}
              className="rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] px-3.5 py-1.5 text-sm font-medium text-[var(--cc-ink)] transition-colors hover:border-[var(--cc-ink)]"
            >
              {content.keep}
            </button>
          </div>
        </>
      ) : (
        <p className="m-0 text-[var(--cc-ink)]">
          {decision === "approve" && day >= CONNECT_ALERT_DAY
            ? content.approvedOutcome
            : decision === "keep" && day >= CONNECT_ALERT_DAY
              ? content.keptOutcome
              : content.idle}
        </p>
      )}
    </motion.div>
  );
}
