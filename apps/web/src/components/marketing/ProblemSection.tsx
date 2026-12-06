import type { MarketingContent } from "@/content/marketing/types";
import { ProblemInteractive } from "./ProblemInteractive";

export function ProblemSection({ content }: { content: MarketingContent["problem"] }) {
  return (
    <section className="problem" id="problem">
      <div className="wrap">
        <div className="problem-head">
          <h2>{content.title}</h2>
          <p>{content.lead}</p>
        </div>
        <ProblemInteractive content={content} />
        <p className="fine">{content.footnote}</p>
      </div>
    </section>
  );
}
