"use client";

import { useEffect, useRef } from "react";
import { useMarketing } from "./MarketingContext";
import { SceneErrorBoundary } from "./SceneErrorBoundary";
import type { HotspotKey, SceneMode } from "./scene";

interface NavConn {
  saveData?: boolean;
}

function SceneCanvasInner({ stageCount }: { stageCount: number }) {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const {
    hot,
    layer,
    stage,
    setLayer,
    setStage,
    setSceneStatus,
    sceneRef,
    dirty,
    needsRedrawRef,
  } = useMarketing();

  const stateSyncRef = useRef({ hot, layer, stage });

  useEffect(() => {
    stateSyncRef.current = { hot, layer, stage };
    dirty();
  }, [hot, layer, stage, dirty]);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;

    const nav = navigator as Navigator & { deviceMemory?: number; connection?: NavConn };
    const weak = (nav.deviceMemory ?? 8) <= 4 || (nav.hardwareConcurrency ?? 8) <= 4;
    const tooWeak = Boolean(nav.connection?.saveData) || (nav.deviceMemory ?? 8) <= 2;

    const reduced = window.matchMedia("(prefers-reduced-motion: reduce)");
    const stepper = window.matchMedia("(max-width: 1100px), (max-height: 679px)");

    let disposed = false;
    let raf = 0;
    let last = 0;
    let sysLastLayer = -1;
    let sysLastP = -1;
    let currentStage = stateSyncRef.current.stage;
    let drag: { x: number; yaw: number } | null = null;
    let timerId = 0;
    let rafBoot = 0;
    let io: IntersectionObserver | null = null;

    const progressOf = (section: HTMLElement) => {
      const r = section.getBoundingClientRect();
      const span = r.height - window.innerHeight;
      return span > 0 ? Math.min(1, Math.max(0, -r.top / span)) : 0;
    };

    const onScroll = () => {
      const sys = document.getElementById("system");
      const loop = document.getElementById("loop");
      if (sys) {
        const sr = sys.getBoundingClientRect();
        if (sr.top < window.innerHeight && sr.bottom > 0) {
          const p = progressOf(sys);
          if (sceneRef.current) {
            sceneRef.current.state.explode = reduced.matches ? 1 : Math.min(1, p * 3.2);
          }
          const i = Math.min(7, Math.max(0, Math.floor((p - 0.2) / 0.1)));
          if (p !== sysLastP && i !== sysLastLayer) {
            sysLastLayer = i;
            setLayer(i);
          }
          sysLastP = p;
        }
      }
      if (loop && !stepper.matches) {
        const lr = loop.getBoundingClientRect();
        if (lr.top <= 1 && lr.bottom >= window.innerHeight) {
          const i = Math.min(stageCount - 1, Math.floor(progressOf(loop) * stageCount));
          if (i !== currentStage) {
            currentStage = i;
            setStage(i);
          }
        }
      }
      dirty();
      startLoop();
    };

    const frame = (t: number) => {
      if (disposed) return;
      const scene = sceneRef.current;
      if (!scene || document.hidden) {
        raf = 0;
        return;
      }

      const dt = Math.min(0.05, (t - last) / 1000 || 0.016);
      last = t;

      let best: HTMLElement | null = null;
      let area = 0;
      const scenes = document.querySelectorAll<HTMLElement>("[data-scene]");
      for (const el of scenes) {
        const slotEl = el.querySelector<HTMLElement>("[data-slot]");
        if (!slotEl) continue;
        const slot = slotEl.getBoundingClientRect();
        const v = Math.max(0, Math.min(slot.bottom, window.innerHeight) - Math.max(slot.top, 0));
        if (v > area) {
          area = v;
          best = el;
        }
      }

      if (!best) {
        if (needsRedrawRef.current) {
          scene.clear();
          needsRedrawRef.current = false;
        }
        raf = 0;
        return;
      }

      raf = requestAnimationFrame(frame);

      needsRedrawRef.current = false;
      const mode = (best.dataset.scene || "hero") as SceneMode;
      scene.state.mode = mode;

      const slotEl = best.querySelector<HTMLElement>("[data-slot]");
      if (!slotEl) return;
      const slot = slotEl.getBoundingClientRect();
      const sec = best.getBoundingClientRect();
      const barEl = document.querySelector<HTMLElement>(".bonyan-mk .bar");
      const top = barEl ? barEl.getBoundingClientRect().bottom : 0;

      scene.render(t / 1000, dt, slot, {
        left: slot.left,
        right: slot.right,
        top: Math.max(slot.top, sec.top, top),
        bottom: Math.min(slot.bottom, sec.bottom),
      });

      if (mode === "hero") {
        const spots = slotEl.querySelectorAll<HTMLElement>(".spot");
        for (const b of spots) {
          const spotId = b.dataset.spot as HotspotKey | undefined;
          if (!spotId || !scene.anchors[spotId]) continue;
          const p = scene.project(scene.anchors[spotId], slot);
          b.style.transform = `translate(${p.x}px, ${p.y}px)`;
          const span = b.querySelector<HTMLElement>("span");
          if (span) {
            const label = span.offsetWidth;
            const flip = p.x + label + 20 > slot.width && p.x > slot.width / 2;
            const left = flip ? p.x - 12 - label : p.x + 12;
            b.classList.toggle("flip", flip);
            span.style.translate = `${Math.min(slot.width - label - 8, Math.max(8, left)) - left}px 0`;
          }
          b.classList.add("ready");
        }
      }

      if (mode === "system") {
        const tag = slotEl.querySelector<HTMLElement>("[data-layertag]");
        if (tag) {
          const curLayer = stateSyncRef.current.layer;
          const p = scene.project(scene.layerPoint(curLayer), slot, scene.layerOffset(curLayer));
          const x = Math.max(4, Math.min(p.x - tag.offsetWidth - 12, slot.width - tag.offsetWidth - 4));
          tag.style.transform = `translate(${x}px, ${p.y - 12}px)`;
          tag.style.opacity = scene.explodeNow() > 0.4 ? "1" : "0";
        }
      }
    };

    const startLoop = () => {
      if (disposed || raf || !sceneRef.current || document.hidden) return;
      last = performance.now();
      raf = requestAnimationFrame(frame);
    };

    const onVisibilityChange = () => {
      if (document.hidden) {
        if (raf) {
          cancelAnimationFrame(raf);
          raf = 0;
        }
      } else {
        dirty();
        startLoop();
      }
    };

    const onPointerDown = (e: PointerEvent) => {
      const target = e.target as HTMLElement | null;
      if (!target) return;
      const stageEl = target.closest(".hero-stage, .final .stage");
      if (stageEl && sceneRef.current && !target.closest("button")) {
        drag = { x: e.clientX, yaw: sceneRef.current.state.yaw };
      }
    };

    const onPointerMove = (e: PointerEvent) => {
      const scene = sceneRef.current;
      if (!scene) return;
      if (drag) {
        scene.state.yaw = Math.max(-34, Math.min(34, drag.yaw - (e.clientX - drag.x) * 0.18));
        dirty();
        startLoop();
        return;
      }
      if (e.pointerType !== "mouse" || reduced.matches) return;
      if (window.scrollY < window.innerHeight) {
        scene.state.yaw = (e.clientX / window.innerWidth - 0.5) * 10;
        scene.state.tilt = (e.clientY / window.innerHeight - 0.5) * 5;
      }
    };

    const onPointerUp = () => {
      drag = null;
    };

    const onContextLost = (e: Event) => {
      e.preventDefault();
      if (raf) {
        cancelAnimationFrame(raf);
        raf = 0;
      }
      sceneRef.current = null;
      setSceneStatus("fallback");
    };

    // IntersectionObserver for .enter animations
    if (!reduced.matches && "IntersectionObserver" in window) {
      io = new IntersectionObserver(
        (list) => {
          list.forEach((entry) => {
            if (entry.isIntersecting) {
              entry.target.classList.add("enter");
              io?.unobserve(entry.target);
            }
          });
        },
        { rootMargin: "0px 0px -10% 0px" },
      );
      const targets = document.querySelectorAll(
        ".bonyan-mk .head, .bonyan-mk .problem-head, .bonyan-mk .window, .bonyan-mk .paper, .bonyan-mk .roles h2, .bonyan-mk .role-grid, .bonyan-mk .diff h2, .bonyan-mk .chain, .bonyan-mk .register, .bonyan-mk .next li",
      );
      targets.forEach((el) => {
        if (el.getBoundingClientRect().top > window.innerHeight) io?.observe(el);
      });
    }

    const start3d = async () => {
      if (disposed) return;
      try {
        const mod = await import("./scene");
        if (disposed) return;
        const created = mod.createScene(canvas, { lowPower: weak });
        created.state.focus = stateSyncRef.current.hot;
        created.state.stage = stateSyncRef.current.stage;
        created.state.layer = stateSyncRef.current.layer;
        sceneRef.current = created;
        setSceneStatus("ready");
        onScroll();
        startLoop();
      } catch {
        if (!disposed) setSceneStatus("fallback");
      }
    };

    canvas.addEventListener("webglcontextlost", onContextLost);
    document.addEventListener("visibilitychange", onVisibilityChange);
    document.addEventListener("pointerdown", onPointerDown);
    window.addEventListener("pointermove", onPointerMove);
    window.addEventListener("pointerup", onPointerUp);
    window.addEventListener("pointercancel", onPointerUp);
    window.addEventListener("scroll", onScroll, { passive: true });
    window.addEventListener("resize", onScroll);

    if (document.fonts?.ready) {
      document.fonts.ready.then(() => {
        if (!disposed) {
          dirty();
          onScroll();
        }
      });
    }

    if (tooWeak) {
      setSceneStatus("fallback");
    } else {
      rafBoot = requestAnimationFrame(() => {
        timerId = window.setTimeout(start3d, 60);
      });
    }

    return () => {
      disposed = true;
      cancelAnimationFrame(rafBoot);
      window.clearTimeout(timerId);
      if (raf) cancelAnimationFrame(raf);
      io?.disconnect();
      canvas.removeEventListener("webglcontextlost", onContextLost);
      document.removeEventListener("visibilitychange", onVisibilityChange);
      document.removeEventListener("pointerdown", onPointerDown);
      window.removeEventListener("pointermove", onPointerMove);
      window.removeEventListener("pointerup", onPointerUp);
      window.removeEventListener("pointercancel", onPointerUp);
      window.removeEventListener("scroll", onScroll);
      window.removeEventListener("resize", onScroll);
      sceneRef.current?.dispose();
      sceneRef.current = null;
    };
  }, [dirty, needsRedrawRef, sceneRef, setLayer, setSceneStatus, setStage, stageCount]);

  return <canvas id="gl" ref={canvasRef} aria-hidden="true" />;
}

export function SceneCanvas({ stageCount }: { stageCount: number }) {
  const { setSceneStatus } = useMarketing();
  return (
    <SceneErrorBoundary onError={() => setSceneStatus("fallback")}>
      <SceneCanvasInner stageCount={stageCount} />
    </SceneErrorBoundary>
  );
}
