"use client";

import { useState } from "react";
import { AnimatePresence, motion } from "motion/react";
import type { LandingContent } from "@/content/landing.types";

interface RolesProps {
  content: LandingContent["roles"];
}

export function Roles({ content }: RolesProps) {
  const [selectedRole, setSelectedRole] = useState(0);
  const [checked, setChecked] = useState<Record<string, boolean>>({});

  const role = content.items[selectedRole] ?? content.items[0];
  const checkedCount = role.tasks.filter(
    (_, idx) => checked[`${selectedRole}-${idx}`],
  ).length;

  const toggleTask = (idx: number) => {
    const key = `${selectedRole}-${idx}`;
    setChecked((prev) => ({ ...prev, [key]: !prev[key] }));
  };

  return (
    <section
      id="roles"
      data-cc-reveal
      className="mx-auto max-w-[1320px] px-[clamp(14px,3vw,40px)] pt-20 pb-5"
    >
      <span className="mb-1.5 block font-mono text-xs font-semibold tracking-wider text-[var(--cc-steel)]">
        06
      </span>
      <h2 className="mb-3 text-[clamp(2rem,4vw,3.2rem)] leading-[1.08] font-extrabold text-[var(--cc-ink)]">
        {content.heading}
      </h2>

      <div
        role="tablist"
        aria-label={content.heading}
        className="mt-4.5 mb-2.5 flex flex-wrap gap-2"
      >
        {content.items.map((item, i) => {
          const active = i === selectedRole;
          return (
            <button
              key={item.title}
              type="button"
              role="tab"
              aria-selected={active}
              onClick={() => setSelectedRole(i)}
              className={`rounded-[5px] border px-3.5 py-1.5 text-sm font-medium transition-colors ${
                active
                  ? "border-[var(--cc-ink)] bg-[var(--cc-ink)] text-[var(--cc-paper)]"
                  : "border-[var(--cc-rule)] bg-[var(--cc-surface)] text-[var(--cc-ink)] hover:border-[var(--cc-ink)]"
              }`}
            >
              {item.title}
            </button>
          );
        })}
      </div>

      <AnimatePresence mode="wait" initial={false}>
        <motion.div
          key={selectedRole}
          initial={{ opacity: 0, y: 6 }}
          animate={{ opacity: 1, y: 0 }}
          exit={{ opacity: 0, y: -6 }}
          transition={{ duration: 0.18 }}
          className="grid grid-cols-1 gap-6 rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] p-4.5 md:grid-cols-[1fr_1.5fr]"
        >
          <div>
            <p className="mt-0 mb-1 text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
              {content.openForLabel}
            </p>
            <h3 className="mt-0 mb-1 text-[1.15rem] font-semibold text-[var(--cc-ink)]">
              {role.title}
            </h3>
            <p
              className="mt-2.5 mb-0 inline-block rounded-[3px] border border-current px-1.5 text-[0.72rem] font-semibold"
              style={{ color: "var(--cc-steel)" }}
            >
              {role.offline ? content.deviceOffline : content.deviceBigScreen}
            </p>
            <div className="mt-3.5 flex items-center gap-2.5">
              <div className="h-1.5 flex-1 overflow-hidden rounded-[2px] bg-[var(--cc-paper-2)]">
                <div
                  className="h-full bg-[var(--cc-steel)] transition-[width] duration-200"
                  style={{ width: `${(checkedCount / 3) * 100}%` }}
                />
              </div>
              <span className="font-mono text-[0.78rem] font-semibold text-[var(--cc-ink-2)]">
                {checkedCount}/3
              </span>
            </div>
          </div>

          <ul className="m-0 list-none p-0">
            {role.tasks.map((task, idx) => {
              const isChecked = !!checked[`${selectedRole}-${idx}`];
              return (
                <li
                  key={task}
                  className="border-b border-[var(--cc-rule)] py-3 text-base last:border-b-0"
                >
                  <button
                    type="button"
                    aria-pressed={isChecked}
                    onClick={() => toggleTask(idx)}
                    className={`flex w-full gap-2.5 border-0 bg-transparent p-0 text-start ${
                      isChecked
                        ? "text-[var(--cc-ink-2)] line-through"
                        : "text-[var(--cc-ink)]"
                    }`}
                  >
                    <span aria-hidden>{isChecked ? "☑" : "☐"}</span>
                    <span>{task}</span>
                  </button>
                </li>
              );
            })}
          </ul>
        </motion.div>
      </AnimatePresence>

      <p className="mt-2.5 text-[0.85rem] text-[var(--cc-ink-2)]">
        {content.alsoNote}
      </p>
    </section>
  );
}
