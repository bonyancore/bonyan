import type { LandingContent } from "@/content/landing.types";

interface ScheduleProps {
  content: LandingContent["schedule"];
}

export function Schedule({ content }: ScheduleProps) {
  return (
    <section
      id="sched"
      data-cc-reveal
      className="mx-auto max-w-[1320px] px-[clamp(14px,3vw,40px)] pt-20 pb-5"
    >
      <span className="mb-1.5 block font-mono text-xs font-semibold tracking-wider text-[var(--cc-steel)]">
        07
      </span>
      <h2 className="mb-3 text-[clamp(2rem,4vw,3.2rem)] leading-[1.08] font-extrabold text-[var(--cc-ink)]">
        {content.heading}
      </h2>

      <div className="mt-5 grid grid-cols-1 gap-3 md:grid-cols-2">
        {content.rows.map((row, idx) => (
          <div
            key={row.title}
            className="flex gap-3.5 rounded-[6px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] p-4 transition-colors hover:border-[var(--cc-ink-2)]"
          >
            <span className="font-mono text-xs font-semibold text-[var(--cc-steel)]">
              0{idx + 1}
            </span>
            <div>
              <h3 className="m-0 text-base font-semibold text-[var(--cc-ink)]">
                {row.title}
              </h3>
              <p className="mt-1 mb-0 text-[0.9rem] leading-relaxed text-[var(--cc-ink-2)]">
                {row.body}
              </p>
            </div>
          </div>
        ))}
      </div>

      <p className="mt-3 text-[0.85rem] text-[var(--cc-ink-2)]">
        {content.footnote}
      </p>
    </section>
  );
}
