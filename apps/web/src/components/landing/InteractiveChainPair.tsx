"use client";

import { useState } from "react";
import type { LandingContent } from "@/content/landing.types";
import { LeakPipeline } from "./LeakPipeline";
import { LifecycleHub } from "./LifecycleHub";

interface InteractiveChainPairProps {
  leaks: LandingContent["leaks"];
  hub: LandingContent["hub"];
}

export function InteractiveChainPair({
  leaks,
  hub,
}: InteractiveChainPairProps) {
  const [selectedStage, setSelectedStage] = useState(2);

  const stageTitles = hub.stages.map((s) => s.title);

  const handleJumpToStage = (stageIndex: number) => {
    setSelectedStage(stageIndex);
    const target = document.getElementById("sol");
    if (target) {
      const reduced = window.matchMedia(
        "(prefers-reduced-motion: reduce)",
      ).matches;
      target.scrollIntoView({ behavior: reduced ? "auto" : "smooth" });
    }
  };

  return (
    <>
      <LeakPipeline
        content={leaks}
        stageTitles={stageTitles}
        onJumpToStage={handleJumpToStage}
      />
      <LifecycleHub
        content={hub}
        selectedStage={selectedStage}
        onSelectStage={setSelectedStage}
      />
    </>
  );
}
