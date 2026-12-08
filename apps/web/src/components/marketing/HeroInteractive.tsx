"use client";

import type { MarketingContent } from "@/content/marketing/types";
import { scrollToMarketingSection } from "./MarketingHeader";
import { FallbackTower } from "./scene/FallbackTower";
import { useMarketing } from "./scene/MarketingContext";

export function HeroActions({ content }: { content: MarketingContent["hero"] }) {
  const { openDialog } = useMarketing();

  return (
    <>
      <div className="actions">
        <button
          type="button"
          className="btn btn-primary"
          onClick={() => scrollToMarketingSection("system")}
        >
          {content.exploreCta}
        </button>
        <button type="button" className="btn" onClick={() => openDialog("demo")}>
          {content.demoCta}
        </button>
      </div>
      <p className="fine hero-status">
        <i className="dot" aria-hidden="true" />
        {content.inDevelopment}{" "}
        <button
          type="button"
          className="link"
          onClick={() => scrollToMarketingSection("status")}
        >
          {content.seeBuiltLink}
        </button>
      </p>
    </>
  );
}

export function HeroStage({ content }: { content: MarketingContent["hero"] }) {
  const { hot, setHot, sceneStatus } = useMarketing();

  return (
    <div className="stage hero-stage" data-slot="">
      {sceneStatus === "fallback" && <FallbackTower />}
      {sceneStatus === "loading" && (
        <div className="load" data-load="">
          {content.loadingScene}
        </div>
      )}
      <div className="spots">
        {content.hotspots.map((h) => (
          <button
            key={h.id}
            type="button"
            className="spot"
            data-spot={h.id}
            aria-label={h.label}
            aria-pressed={h.id === hot}
            onClick={() => setHot(h.id)}
          >
            <i aria-hidden="true" />
            <span>{h.label}</span>
          </button>
        ))}
      </div>
    </div>
  );
}

export function HeroTitleNote({ content }: { content: MarketingContent["hero"] }) {
  const { hot } = useMarketing();
  const active = content.hotspots.find((h) => h.id === hot) ?? content.hotspots[0];

  return (
    <div className="tb-note" aria-live="polite" data-hotnote="">
      <strong>{active.label}</strong>
      <p>{active.text}</p>
    </div>
  );
}
