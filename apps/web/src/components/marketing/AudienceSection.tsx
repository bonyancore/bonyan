import type { MarketingContent } from "@/content/marketing/types";

export function AudienceSection({ content }: { content: MarketingContent["audience"] }) {
  return (
    <section className="audience" aria-label={content.ariaLabel}>
      <div className="wrap">
        <p>{content.lead}</p>
        <ul>
          {content.items.map((item) => (
            <li key={item}>{item}</li>
          ))}
        </ul>
      </div>
    </section>
  );
}
