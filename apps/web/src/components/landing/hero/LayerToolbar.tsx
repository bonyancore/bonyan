"use client";

import type { LandingContent } from "@/content/landing.types";
import { useSiteClockStore, type LayerState } from "@/lib/site-clock/store";

interface LayerToolbarProps {
  content: LandingContent["hero"]["layers"];
}

const LAYER_KEYS: Array<{ key: keyof LayerState; labelKey: "facade" | "mep" | "crew" }> = [
  { key: "facade", labelKey: "facade" },
  { key: "mep", labelKey: "mep" },
  { key: "crew", labelKey: "crew" },
];

export function LayerToolbar({ content }: LayerToolbarProps) {
  const layers = useSiteClockStore((s) => s.layers);
  const explode = useSiteClockStore((s) => s.explode);
  const toggleLayer = useSiteClockStore((s) => s.toggleLayer);
  const setExplode = useSiteClockStore((s) => s.setExplode);

  return (
    <div className="flex h-[43px] flex-none items-center gap-1.5 overflow-x-auto border-b border-[var(--cc-rule)] px-2.5">
      {LAYER_KEYS.map(({ key, labelKey }) => {
        const active = layers[key];
        return (
          <button
            key={key}
            type="button"
            aria-pressed={active}
            onClick={() => toggleLayer(key)}
            className={`whitespace-nowrap rounded-[5px] border px-2.5 py-1 text-[0.8rem] font-medium transition-colors ${
              active
                ? "border-[var(--cc-steel)] bg-[var(--cc-steel)] text-[var(--cc-paper)]"
                : "border-[var(--cc-rule)] bg-[var(--cc-surface)] text-[var(--cc-ink)] hover:border-[var(--cc-ink)]"
            }`}
          >
            {content[labelKey]}
          </button>
        );
      })}

      <label className="ms-auto flex items-center gap-1.5 whitespace-nowrap text-[0.78rem] text-[var(--cc-ink-2)]">
        <span>{content.explode}</span>
        <input
          type="range"
          min={0}
          max={1}
          step={0.01}
          value={explode}
          onChange={(e) => setExplode(Number(e.target.value))}
          aria-label={content.explode}
          className="m-0 w-20 accent-[var(--cc-signal-text)]"
        />
      </label>
    </div>
  );
}
