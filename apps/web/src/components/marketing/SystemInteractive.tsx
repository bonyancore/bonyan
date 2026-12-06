"use client";

import type { BuildStatus, MarketingContent } from "@/content/marketing/types";
import { StatusChip } from "./BrandMark";
import { FallbackTower } from "./scene/FallbackTower";
import { useMarketing } from "./scene/MarketingContext";

export function SystemLayers({
  layers,
  statusLabels,
}: {
  layers: MarketingContent["system"]["layers"];
  statusLabels: Record<BuildStatus, string>;
}) {
  const { layer, setLayer } = useMarketing();
  const active = layers[layer] ?? layers[0];

  const reversed = layers.map((l, i) => ({ l, i })).reverse();

  return (
    <>
      <ol className="layers">
        {reversed.map(({ l, i }) => (
          <li key={l.name}>
            <button
              type="button"
              data-layer={i}
              aria-pressed={i === layer}
              onClick={() => setLayer(i, true)}
            >
              {l.name}
            </button>
          </li>
        ))}
      </ol>
      <div className="layer-note" aria-live="polite">
        <p>
          <strong>{active.name}</strong>{" "}
          <StatusChip status={active.st} label={statusLabels[active.st]} />
        </p>
        <p>{active.shares}</p>
      </div>
    </>
  );
}

export function SystemStage({ layers }: { layers: MarketingContent["system"]["layers"] }) {
  const { layer, sceneStatus } = useMarketing();
  const active = layers[layer] ?? layers[0];

  return (
    <div className="stage" data-slot="">
      {sceneStatus === "fallback" && <FallbackTower />}
      <div className="layer-tag" data-layertag="">
        {active.name}
      </div>
    </div>
  );
}
