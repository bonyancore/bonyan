import type { MarketingContent } from "@/content/marketing/types";
import { ProductInteractive } from "./ProductInteractive";

export function ProductSection({ content }: { content: MarketingContent["product"] }) {
  return (
    <section className="product" id="product">
      <div className="wrap">
        <div className="head">
          <h2>{content.title}</h2>
          <p className="lead">{content.lead}</p>
        </div>
        <ProductInteractive content={content} />
      </div>
    </section>
  );
}
