import type { MarketingContent } from "@/content/marketing/types";
import { LoopInteractive } from "./LoopInteractive";

export function LoopSection({
  content,
  statusLabels,
}: {
  content: MarketingContent["loop"];
  statusLabels: MarketingContent["statusLabels"];
}) {
  return (
    <section className="loop" data-scene="loop" id="loop">
      <div className="pin">
        <div className="loop-head">
          <h2>{content.title}</h2>
          <p>{content.lead}</p>
        </div>
        <LoopInteractive content={content} statusLabels={statusLabels} />
      </div>
    </section>
  );
}
