import type { MarketingContent } from "@/content/marketing/types";
import { HeroActions, HeroStage, HeroTitleNote } from "./HeroInteractive";

export function HeroSection({ content }: { content: MarketingContent["hero"] }) {
  return (
    <section className="hero" data-scene="hero" id="hero">
      <div className="hero-copy">
        <h1>{content.title}</h1>
        <p className="lead">{content.lead}</p>
        <HeroActions content={content} />
      </div>
      <HeroStage content={content} />
      <div className="titleblock">
        <HeroTitleNote content={content} />
        <p className="tb-demo">{content.projectNote}</p>
      </div>
    </section>
  );
}
