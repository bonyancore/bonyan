"use client";

import { useEffect, useRef } from "react";
import { AnimatePresence, motion } from "motion/react";
import type { LandingContent } from "@/content/landing.types";

interface LifecycleHubProps {
  content: LandingContent["hub"];
  selectedStage: number;
  onSelectStage: (idx: number) => void;
}

export function LifecycleHub({
  content,
  selectedStage,
  onSelectStage,
}: LifecycleHubProps) {
  const timerRef = useRef<ReturnType<typeof setInterval> | null>(null);

  useEffect(() => {
    return () => {
      if (timerRef.current) clearInterval(timerRef.current);
    };
  }, []);

  const handleRunChain = () => {
    if (timerRef.current) clearInterval(timerRef.current);
    const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    let current = 0;
    onSelectStage(0);
    timerRef.current = setInterval(
      () => {
        current += 1;
        if (current >= content.stages.length) {
          if (timerRef.current) clearInterval(timerRef.current);
          return;
        }
        onSelectStage(current);
      },
      reduced ? 250 : 900,
    );
  };

  const activeStage = content.stages[selectedStage] ?? content.stages[0];
  const n = content.stages.length;

  return (
    <section
      id="sol"
      data-cc-reveal
      className="mx-auto max-w-[1320px] px-[clamp(14px,3vw,40px)] pt-20 pb-5"
    >
      <span className="mb-1.5 block font-mono text-xs font-semibold tracking-wider text-[var(--cc-steel)]">
        02
      </span>
      <h2 className="mb-3 text-[clamp(2rem,4vw,3.2rem)] leading-[1.08] font-extrabold text-[var(--cc-ink)]">
        {content.heading}
      </h2>
      <p className="mt-0 mb-4 max-w-[44em] text-[1.05rem] text-[var(--cc-ink-2)]">
        {content.sub}
      </p>

      <button
        type="button"
        onClick={handleRunChain}
        className="mt-2 rounded-[5px] border border-[var(--cc-signal)] bg-[var(--cc-signal)] px-3.5 py-1.5 text-sm font-semibold text-[var(--cc-on-signal)] transition-colors hover:border-[var(--cc-ink)]"
      >
        {content.runChain}
      </button>

      <div className="mt-5 grid grid-cols-1 items-start gap-3 md:grid-cols-[minmax(280px,0.9fr)_1.1fr]">
        <div className="relative m-auto aspect-square w-full max-w-[500px]">
          <svg
            viewBox="0 0 100 100"
            className="absolute inset-0 block size-full"
            aria-hidden
          >
            <circle
              cx={50}
              cy={50}
              r={38}
              fill="none"
              stroke="var(--cc-rule)"
              strokeWidth={0.5}
              strokeDasharray="1.5 1.5"
            />
            {content.stages.map((_, i) => {
              const angle = -Math.PI / 2 + (i * 2 * Math.PI) / n;
              const x = (50 + 38 * Math.cos(angle)).toFixed(1);
              const y = (50 + 38 * Math.sin(angle)).toFixed(1);
              const on = i === selectedStage;
              return (
                <line
                  key={i}
                  x1={50}
                  y1={50}
                  x2={x}
                  y2={y}
                  stroke={on ? "var(--cc-signal)" : "var(--cc-rule)"}
                  strokeWidth={on ? 0.9 : 0.5}
                />
              );
            })}
          </svg>

          <div className="absolute inset-[33%] grid place-content-center rounded-full border border-[var(--cc-rule)] bg-[var(--cc-surface)] p-1.5 text-center leading-tight">
            <b className="text-[0.82rem] text-[var(--cc-ink)]">
              {content.centerTitle}
            </b>
            <span className="text-[0.68rem] text-[var(--cc-ink-2)]">
              {content.centerSub}
            </span>
          </div>

          {content.stages.map((stage, i) => {
            const angle = -Math.PI / 2 + (i * 2 * Math.PI) / n;
            const x = `${(50 + 38 * Math.cos(angle)).toFixed(1)}%`;
            const y = `${(50 + 38 * Math.sin(angle)).toFixed(1)}%`;
            const on = i === selectedStage;

            return (
              <button
                key={stage.title}
                type="button"
                aria-pressed={on}
                onClick={() => onSelectStage(i)}
                style={{ left: x, top: y }}
                className={`absolute grid size-16 -translate-x-1/2 -translate-y-1/2 place-content-center rounded-full border-[1.5px] p-0 font-mono text-[0.8rem] font-medium leading-[1.15] transition-colors ${
                  on
                    ? "border-[var(--cc-signal)] bg-[var(--cc-signal)] text-[var(--cc-on-signal)]"
                    : "border-[var(--cc-ink-2)] bg-[var(--cc-surface)] text-[var(--cc-ink)]"
                }`}
              >
                <span>{i + 1}</span>
                <i
                  className={`max-w-[58px] font-sans text-[0.6rem] font-medium not-italic ${
                    on ? "text-[var(--cc-on-signal)]" : "text-[var(--cc-ink-2)]"
                  }`}
                >
                  {content.shortNames[i]}
                </i>
              </button>
            );
          })}
        </div>

        <AnimatePresence mode="wait" initial={false}>
          <motion.div
            key={selectedStage}
            initial={{ opacity: 0, y: 6 }}
            animate={{ opacity: 1, y: 0 }}
            exit={{ opacity: 0, y: -6 }}
            transition={{ duration: 0.18 }}
            className="rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] p-4.5"
          >
            <div className="flex items-center justify-between gap-2">
              <h3 className="mt-0 mb-1 text-[1.15rem] font-semibold text-[var(--cc-ink)]">
                {activeStage.title}
              </h3>
              <span className="rounded-[3px] border border-[var(--cc-rule)] bg-[var(--cc-paper)] px-2 py-0.5 font-mono text-[0.72rem] font-medium text-[var(--cc-ink-2)]">
                0{selectedStage + 1} / 0{n}
              </span>
            </div>

            <p className="mt-3.5 mb-1 text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
              {content.doesLabel}
            </p>
            <p className="m-0 text-[var(--cc-ink)]">{activeStage.does}</p>

            <p className="mt-3.5 mb-1 text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
              {content.automatesLabel}
            </p>
            <p className="m-0 text-[var(--cc-ink)]">{activeStage.automates}</p>

            <p className="mt-3.5 mb-1 text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
              {content.recordsLabel}
            </p>
            <div className="flex flex-wrap items-center gap-1.5">
              {activeStage.records.map((rec, idx) => (
                <span key={rec} className="inline-flex items-center gap-1.5">
                  <span className="rounded-[4px] border border-[var(--cc-rule)] bg-[var(--cc-paper)] px-2 py-0.5 font-mono text-[0.8rem] font-medium text-[var(--cc-ink)]">
                    {rec}
                  </span>
                  {idx < activeStage.records.length - 1 && (
                    <span aria-hidden className="text-[var(--cc-ink-2)]">
                      →
                    </span>
                  )}
                </span>
              ))}
            </div>
          </motion.div>
        </AnimatePresence>
      </div>
    </section>
  );
}
