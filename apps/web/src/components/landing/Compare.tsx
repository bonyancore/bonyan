"use client";

import { useState } from "react";
import { AnimatePresence, motion } from "motion/react";
import type { LandingContent } from "@/content/landing.types";

interface CompareProps {
  content: LandingContent["compare"];
}

export function Compare({ content }: CompareProps) {
  const [selectedCategory, setSelectedCategory] = useState(0);
  const activeCat =
    content.categories[selectedCategory] ?? content.categories[0];

  const scoreLabel = (v: 0 | 1 | 2) =>
    v === 2
      ? `✓ ${content.yes}`
      : v === 1
        ? `◐ ${content.partly}`
        : `✕ ${content.no}`;
  const scoreColor = (v: 0 | 1 | 2) =>
    v === 2
      ? "var(--cc-ok)"
      : v === 1
        ? "var(--cc-warn)"
        : "var(--cc-crit)";

  return (
    <section
      data-cc-reveal
      className="mx-auto max-w-[1320px] px-[clamp(14px,3vw,40px)] pt-20 pb-5"
    >
      <span className="mb-1.5 block font-mono text-xs font-semibold tracking-wider text-[var(--cc-steel)]">
        05
      </span>
      <h2 className="mb-3 text-[clamp(2rem,4vw,3.2rem)] leading-[1.08] font-extrabold text-[var(--cc-ink)]">
        {content.heading}
      </h2>
      <p className="mt-0 mb-5 max-w-[44em] text-[1.05rem] text-[var(--cc-ink-2)]">
        {content.sub}
      </p>

      <div className="mt-5 overflow-x-auto rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)]">
        <table className="w-full min-w-[720px] border-collapse text-[0.92rem]">
          <thead>
            <tr>
              <th className="border-b-2 border-[var(--cc-ink)] px-3.5 py-3 text-start font-semibold" />
              {content.columns.map((col, idx) => (
                <th
                  key={col}
                  className="border-b-2 border-[var(--cc-ink)] px-3.5 py-3 text-start font-semibold"
                  style={
                    idx === 3
                      ? {
                          backgroundColor:
                            "color-mix(in srgb, var(--cc-signal) 14%, var(--cc-surface))",
                        }
                      : undefined
                  }
                >
                  {col}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {content.rows.map((row) => (
              <tr key={row.label} className="last:[&>td]:border-b-0">
                <th className="border-b border-[var(--cc-rule)] px-3.5 py-3 text-start font-semibold">
                  {row.label}
                </th>
                {row.scores.map((score, idx) => (
                  <td
                    key={idx}
                    className="border-b border-[var(--cc-rule)] px-3.5 py-3 font-semibold"
                    style={{
                      color: scoreColor(score),
                      backgroundColor:
                        idx === 3
                          ? "color-mix(in srgb, var(--cc-signal) 14%, var(--cc-surface))"
                          : undefined,
                    }}
                  >
                    {scoreLabel(score)}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <div
        role="tablist"
        aria-label={content.heading}
        className="mt-4.5 mb-2.5 flex flex-wrap gap-2"
      >
        {content.categories.map((cat, i) => {
          const active = i === selectedCategory;
          return (
            <button
              key={cat.title}
              type="button"
              role="tab"
              aria-selected={active}
              onClick={() => setSelectedCategory(i)}
              className={`rounded-[5px] border px-3.5 py-1.5 text-sm font-medium transition-colors ${
                active
                  ? "border-[var(--cc-ink)] bg-[var(--cc-ink)] text-[var(--cc-paper)]"
                  : "border-[var(--cc-rule)] bg-[var(--cc-surface)] text-[var(--cc-ink)] hover:border-[var(--cc-ink)]"
              }`}
            >
              {cat.title}
            </button>
          );
        })}
      </div>

      <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
        <AnimatePresence mode="wait" initial={false}>
          <motion.div
            key={selectedCategory}
            initial={{ opacity: 0, y: 6 }}
            animate={{ opacity: 1, y: 0 }}
            exit={{ opacity: 0, y: -6 }}
            transition={{ duration: 0.18 }}
            className="rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] p-4.5"
          >
            <h3 className="mt-0 mb-1 text-[1.15rem] font-semibold text-[var(--cc-ink)]">
              {activeCat.title}
            </h3>
            <p className="mt-3.5 mb-1 text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
              {content.whereFine}
            </p>
            <p className="m-0 text-[var(--cc-ink)]">{activeCat.fine}</p>
            <p className="mt-3.5 mb-1 text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
              {content.whereBreaks}
            </p>
            <p className="m-0 text-[var(--cc-ink)]">{activeCat.breaks}</p>
          </motion.div>
        </AnimatePresence>

        <div className="rounded-[6px] border border-[var(--cc-signal)] bg-[var(--cc-surface)] p-4.5">
          <h3 className="mt-0 mb-1 text-[1.15rem] font-semibold text-[var(--cc-ink)]">
            Bonyan
          </h3>
          <p className="mt-3.5 mb-1 text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
            {content.whereFine}
          </p>
          <p className="m-0 text-[var(--cc-ink)]">{content.connectFits}</p>
          <p className="mt-3.5 mb-1 text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
            {content.connectAsksLabel}
          </p>
          <p className="m-0 text-[var(--cc-ink)]">{content.connectAsksBody}</p>
        </div>
      </div>

      <p className="mt-2.5 text-[0.85rem] text-[var(--cc-ink-2)]">
        {content.note}
      </p>
    </section>
  );
}
