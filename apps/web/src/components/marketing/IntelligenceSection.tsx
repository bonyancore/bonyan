import type { MarketingContent } from "@/content/marketing/types";
import { IntelligenceInteractive } from "./IntelligenceInteractive";

export function IntelligenceSection({
  content,
}: {
  content: MarketingContent["intelligence"];
}) {
  return (
    <section className="intel" id="intelligence">
      <IntelligenceInteractive content={content} />
    </section>
  );
}
