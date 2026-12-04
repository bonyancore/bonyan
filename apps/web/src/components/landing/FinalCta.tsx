import { Link } from "@/i18n/navigation";
import type { LandingContent } from "@/content/landing.types";

interface FinalCtaProps {
  content: LandingContent["cta"];
  brand: string;
}

export function FinalCta({ content, brand }: FinalCtaProps) {
  return (
    <footer
      id="go"
      data-cc-reveal
      className="mt-20 bg-[var(--cc-ink)] pt-18 pb-10 text-center text-[var(--cc-paper)]"
    >
      <div className="mx-auto max-w-[1320px] px-[clamp(14px,3vw,40px)]">
        <h2 className="mx-auto mb-3 max-w-[14em] text-[clamp(2rem,4vw,3.2rem)] leading-[1.08] font-extrabold">
          {content.heading}
        </h2>
        <p className="mx-auto mt-0 mb-6 max-w-[36em] opacity-80">
          {content.sub}
        </p>
        <Link
          href="/dashboard"
          className="inline-block rounded-[5px] border border-[var(--cc-signal)] bg-[var(--cc-signal)] px-7 py-3.5 font-semibold text-[var(--cc-on-signal)] transition-colors hover:border-[var(--cc-paper)]"
        >
          {content.button}
        </Link>

        <div className="mt-14 flex flex-wrap items-center justify-between gap-3 border-t border-[var(--cc-paper)]/15 pt-6 text-xs opacity-70">
          <span className="font-semibold">{brand}</span>
          <span className="font-mono">EG · SA</span>
        </div>
      </div>
    </footer>
  );
}
