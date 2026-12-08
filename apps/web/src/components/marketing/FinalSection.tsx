import type { MarketingContent } from "@/content/marketing/types";
import { BrandMark } from "./BrandMark";
import { DemoTriggerButton } from "./DemoTriggerButton";
import { FinalStage, FooterNav } from "./FinalInteractive";

export function FinalSection({
  content,
  nav,
  brand,
}: {
  content: MarketingContent["final"];
  nav: MarketingContent["nav"];
  brand: string;
}) {
  return (
    <section className="final" data-scene="final" id="final">
      <div className="final-copy">
        <h2>{content.title}</h2>
        <p>{content.lead}</p>
        <div className="actions">
          <DemoTriggerButton
            kind="demo"
            className="btn btn-light"
            label={content.primaryCta}
          />
          <DemoTriggerButton
            kind="talk"
            className="btn btn-ghost"
            label={content.secondaryCta}
          />
        </div>
      </div>

      <FinalStage />

      <footer>
        <span className="brand">
          <span className="logo">
            <BrandMark />
          </span>
          {brand}
        </span>
        <FooterNav items={nav.items} ariaLabel={nav.footerAriaLabel} />
        <p>{content.footerNote}</p>
      </footer>
    </section>
  );
}
