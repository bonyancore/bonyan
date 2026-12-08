"use client";

import type { MarketingContent } from "@/content/marketing/types";
import { scrollToMarketingSection } from "./MarketingHeader";
import { FallbackTower } from "./scene/FallbackTower";
import { useMarketing } from "./scene/MarketingContext";

export function FinalStage() {
  const { sceneStatus } = useMarketing();
  return (
    <div className="stage" data-slot="">
      {sceneStatus === "fallback" && <FallbackTower />}
    </div>
  );
}

export function FooterNav({ items, ariaLabel }: { items: MarketingContent["nav"]["items"]; ariaLabel: string }) {
  return (
    <nav aria-label={ariaLabel}>
      {items.map((item) => (
        <button
          key={item.id}
          type="button"
          onClick={() => scrollToMarketingSection(item.id)}
        >
          {item.label}
        </button>
      ))}
    </nav>
  );
}
