import type { MarketingContent } from "@/content/marketing/types";
import { SystemLayers, SystemStage } from "./SystemInteractive";

export function SystemSection({
  content,
  statusLabels,
}: {
  content: MarketingContent["system"];
  statusLabels: MarketingContent["statusLabels"];
}) {
  return (
    <section className="system" data-scene="system" id="system">
      <div className="pin">
        <div className="system-copy">
          <h2>{content.title}</h2>
          <p className="lead">{content.lead}</p>
          <SystemLayers layers={content.layers} statusLabels={statusLabels} />
        </div>
        <SystemStage layers={content.layers} />
      </div>
    </section>
  );
}
