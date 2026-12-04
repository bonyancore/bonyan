"use client";

import { useState } from "react";
import { AnimatePresence, motion } from "motion/react";
import type { LandingContent } from "@/content/landing.types";

interface LeakPipelineProps {
  content: LandingContent["leaks"];
  stageTitles: readonly string[];
  onJumpToStage: (stageIndex: number) => void;
}

export function LeakPipeline({
  content,
  stageTitles,
  onJumpToStage,
}: LeakPipelineProps) {
  const [selected, setSelected] = useState(0);
  const [patched, setPatched] = useState<boolean[]>([
    false,
    false,
    false,
    false,
    false,
  ]);

  const patchedCount = patched.filter(Boolean).length;
  const activeItem = content.items[selected];

  const handlePatch = () => {
    setPatched((prev) => prev.map((v, idx) => (idx === selected ? true : v)));
  };

  return (
    <section
      id="breaks"
      data-cc-reveal
      className="mx-auto max-w-[1320px] px-[clamp(14px,3vw,40px)] pt-20 pb-5"
    >
      <span className="mb-1.5 block font-mono text-xs font-semibold tracking-wider text-[var(--cc-steel)]">
        01
      </span>
      <h2 className="mb-3 text-[clamp(2rem,4vw,3.2rem)] leading-[1.08] font-extrabold text-[var(--cc-ink)]">
        {content.heading}
      </h2>
      <p className="mt-0 mb-5 max-w-[44em] text-[1.05rem] text-[var(--cc-ink-2)]">
        {content.sub}
      </p>

      <div className="cc-pipe relative mt-6 mb-4 flex flex-col gap-2 pt-8 sm:flex-row sm:gap-2">
        {content.items.map((item, i) => {
          const isPatched = patched[i];
          const isSelected = selected === i;
          return (
            <button
              key={item.title}
              type="button"
              aria-pressed={isSelected}
              onClick={() => setSelected(i)}
              className={`relative flex flex-1 flex-col items-center gap-1 rounded-[6px] border px-2.5 pt-8 pb-3 text-center text-[0.84rem] leading-snug text-[var(--cc-ink)] transition-colors ${
                isSelected
                  ? "border-[var(--cc-ink)] bg-[var(--cc-surface)]"
                  : "border-transparent bg-transparent hover:border-[var(--cc-rule)] hover:bg-[var(--cc-surface)]/60"
              }`}
            >
              <span
                aria-hidden
                className={`cc-drip ${isPatched ? "cc-drip-fixed" : ""}`}
              />
              <span
                className="font-mono text-[0.68rem] font-semibold"
                style={{
                  color: isPatched ? "var(--cc-ok)" : "var(--cc-signal-text)",
                }}
              >
                0{i + 1} · {isPatched ? "✓" : "!"}
              </span>
              <span className="font-medium">{item.title}</span>
            </button>
          );
        })}
      </div>

      <AnimatePresence mode="wait" initial={false}>
        <motion.div
          key={selected}
          initial={{ opacity: 0, y: 6 }}
          animate={{ opacity: 1, y: 0 }}
          exit={{ opacity: 0, y: -6 }}
          transition={{ duration: 0.18 }}
          className="max-w-[720px] rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] p-4.5"
        >
          <h3 className="mt-0 mb-1 text-[1.15rem] font-semibold text-[var(--cc-ink)]">
            {activeItem.title}
          </h3>
          <p className="m-0 text-[var(--cc-ink)]">{activeItem.body}</p>

          <div className="mt-3 flex flex-wrap gap-2">
            <button
              type="button"
              onClick={handlePatch}
              className="rounded-[5px] border border-[var(--cc-signal)] bg-[var(--cc-signal)] px-3.5 py-1.5 text-sm font-semibold text-[var(--cc-on-signal)] transition-colors hover:border-[var(--cc-ink)]"
            >
              {patched[selected] ? content.patchedLabel : content.patchLabel}
            </button>

            <button
              type="button"
              onClick={() => onJumpToStage(activeItem.stageIndex)}
              className="rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] px-3.5 py-1.5 text-sm font-medium text-[var(--cc-ink)] transition-colors hover:border-[var(--cc-ink)]"
            >
              {content.fixedInLabel}: {stageTitles[activeItem.stageIndex]}
            </button>
          </div>

          <p className="mt-3.5 mb-0 font-sans text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
            {patchedCount}/5 ·{" "}
            {patchedCount === 5
              ? content.closedMessage
              : content.openCountSuffix}
          </p>
        </motion.div>
      </AnimatePresence>
    </section>
  );
}
