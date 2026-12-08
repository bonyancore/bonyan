import type { MarketingContent } from "@/content/marketing/types";
import { StatusChip } from "./BrandMark";

export function StatusSection({
  content,
  statusLabels,
}: {
  content: MarketingContent["status"];
  statusLabels: MarketingContent["statusLabels"];
}) {
  return (
    <section className="status" id="status">
      <div className="wrap">
        <h2>{content.title}</h2>
        <p className="lead">{content.lead}</p>
        <ul className="register">
          {content.register.map((item) => (
            <li key={item.text}>
              <span>{item.text}</span>
              <StatusChip status={item.status} label={statusLabels[item.status]} />
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}
