import type { MarketingContent } from "@/content/marketing/types";
import { RolesInteractive } from "./RolesInteractive";

export function RolesSection({ content }: { content: MarketingContent["roles"] }) {
  return (
    <section className="roles" id="roles">
      <div className="wrap">
        <h2>{content.title}</h2>
        <RolesInteractive content={content} />
        <p className="fine">{content.footnote}</p>
      </div>
    </section>
  );
}
