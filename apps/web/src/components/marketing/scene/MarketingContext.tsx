"use client";

import {
  createContext,
  useCallback,
  useContext,
  useRef,
  useState,
  type MutableRefObject,
  type ReactNode,
} from "react";
import type { HotspotId } from "@/content/marketing/types";
import type { BonyanSceneHandle } from "./scene";

export type SceneStatus = "loading" | "ready" | "fallback";
export type DemoDialogKind = "demo" | "talk";

interface MarketingContextValue {
  hot: HotspotId;
  setHot: (id: HotspotId) => void;
  layer: number;
  setLayer: (index: number, explode?: boolean) => void;
  stage: number;
  setStage: (index: number) => void;
  gotoStage: (index: number) => void;
  sceneStatus: SceneStatus;
  setSceneStatus: (status: SceneStatus) => void;
  dialogOpen: boolean;
  dialogKind: DemoDialogKind;
  openDialog: (kind: DemoDialogKind) => void;
  closeDialog: () => void;
  sceneRef: MutableRefObject<BonyanSceneHandle | null>;
  dirty: () => void;
  needsRedrawRef: MutableRefObject<boolean>;
}

const MarketingContext = createContext<MarketingContextValue | null>(null);

export function MarketingProvider({
  children,
  stageCount,
}: {
  children: ReactNode;
  stageCount: number;
}) {
  const [hot, setHotState] = useState<HotspotId>("slabB");
  const [layer, setLayerState] = useState(0);
  const [stage, setStageState] = useState(0);
  const [sceneStatus, setSceneStatus] = useState<SceneStatus>("loading");
  const [dialogOpen, setDialogOpen] = useState(false);
  const [dialogKind, setDialogKind] = useState<DemoDialogKind>("demo");

  const sceneRef = useRef<BonyanSceneHandle | null>(null);
  const needsRedrawRef = useRef(true);

  const dirty = useCallback(() => {
    needsRedrawRef.current = true;
  }, []);

  const setHot = useCallback(
    (id: HotspotId) => {
      setHotState(id);
      if (sceneRef.current) sceneRef.current.state.focus = id;
      dirty();
    },
    [dirty],
  );

  const setLayer = useCallback(
    (index: number, explode?: boolean) => {
      setLayerState(index);
      if (sceneRef.current) {
        sceneRef.current.state.layer = index;
        if (explode) sceneRef.current.state.explode = 1;
      }
      dirty();
    },
    [dirty],
  );

  const setStage = useCallback(
    (index: number) => {
      const clamped = Math.min(stageCount - 1, Math.max(0, index));
      setStageState(clamped);
      if (sceneRef.current) sceneRef.current.state.stage = clamped;
      dirty();
    },
    [dirty, stageCount],
  );

  const gotoStage = useCallback(
    (index: number) => {
      const clamped = Math.min(stageCount - 1, Math.max(0, index));
      const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
      const stepper = window.matchMedia("(max-width: 1100px), (max-height: 679px)").matches;
      if (!stepper) {
        const loopEl = document.getElementById("loop");
        if (loopEl) {
          const span = loopEl.offsetHeight - window.innerHeight;
          window.scrollTo({
            top: loopEl.offsetTop + (span * (clamped + 0.5)) / stageCount,
            behavior: reduced ? "auto" : "smooth",
          });
        }
      }
      setStage(clamped);
    },
    [setStage, stageCount],
  );

  const openDialog = useCallback((kind: DemoDialogKind) => {
    setDialogKind(kind);
    setDialogOpen(true);
  }, []);

  const closeDialog = useCallback(() => {
    setDialogOpen(false);
  }, []);

  return (
    <MarketingContext.Provider
      value={{
        hot,
        setHot,
        layer,
        setLayer,
        stage,
        setStage,
        gotoStage,
        sceneStatus,
        setSceneStatus,
        dialogOpen,
        dialogKind,
        openDialog,
        closeDialog,
        sceneRef,
        dirty,
        needsRedrawRef,
      }}
    >
      {children}
    </MarketingContext.Provider>
  );
}

export function useMarketing() {
  const ctx = useContext(MarketingContext);
  if (!ctx) throw new Error("useMarketing must be used inside MarketingProvider");
  return ctx;
}
