"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { Canvas, useFrame } from "@react-three/fiber";
import { Html } from "@react-three/drei";
import * as THREE from "three";
import type { LandingContent } from "@/content/landing.types";
import {
  DELIVERY_DAYS,
  LEAK_START_DAY,
  WORK_PACKAGES,
  clamp,
  floorProgress,
  isFloorLeaking,
  progress,
  stopDayForDecision,
} from "@/lib/site-clock/model";
import { useSiteClockStore } from "@/lib/site-clock/store";

interface ThemeColors {
  steel: THREE.Color;
  signal: THREE.Color;
  ink: THREE.Color;
  ink2: THREE.Color;
  rule: THREE.Color;
  paper2: THREE.Color;
  ok: THREE.Color;
}

function readThemeColors(): ThemeColors {
  const el = document.querySelector(".cc-landing") ?? document.documentElement;
  const styles = getComputedStyle(el);
  const read = (name: string, fallback: string) =>
    new THREE.Color(styles.getPropertyValue(name).trim() || fallback);

  return {
    steel: read("--cc-steel", "#1f4e79"),
    signal: read("--cc-signal", "#ef6b1e"),
    ink: read("--cc-ink", "#0f1e2d"),
    ink2: read("--cc-ink-2", "#4a5865"),
    rule: read("--cc-rule", "#cfcdc6"),
    paper2: read("--cc-paper-2", "#e4e2dc"),
    ok: read("--cc-ok", "#2e7d4f"),
  };
}

function buildLatticeGeometry(len: number, width: number, seg: number): THREE.BufferGeometry {
  const h = width / 2;
  const corners: Array<[number, number]> = [
    [-h, -h],
    [h, -h],
    [h, h],
    [-h, h],
  ];
  const positions: number[] = [];
  for (const [cx, cz] of corners) {
    positions.push(cx, 0, cz, cx, len, cz);
  }
  for (let y = 0, i = 0; y < len - 0.001; y += seg, i++) {
    const y2 = Math.min(y + seg, len);
    for (let j = 0; j < 4; j++) {
      const a = corners[j];
      const b = corners[(j + 1) % 4];
      positions.push(a[0], y2, a[1], b[0], y2, b[1]);
      if ((i + j) % 2) {
        positions.push(a[0], y, a[1], b[0], y2, b[1]);
      } else {
        positions.push(a[0], y2, a[1], b[0], y, b[1]);
      }
    }
  }
  const geom = new THREE.BufferGeometry();
  geom.setAttribute("position", new THREE.Float32BufferAttribute(positions, 3));
  return geom;
}

interface TowerSceneProps {
  packages: readonly string[];
  reducedMotion: boolean;
  yawRef: React.MutableRefObject<number>;
  velRef: React.MutableRefObject<number>;
  draggingRef: React.MutableRefObject<boolean>;
}

function TowerScene({
  packages,
  reducedMotion,
  yawRef,
  velRef,
  draggingRef,
}: TowerSceneProps) {
  const rootRef = useRef<THREE.Group>(null);
  const coreRef = useRef<THREE.LineSegments>(null);
  const coreFillRef = useRef<THREE.Mesh>(null);
  const jibRef = useRef<THREE.Group>(null);
  const trolleyRef = useRef<THREE.Group>(null);
  const cableRef = useRef<THREE.Mesh>(null);
  const loadRef = useRef<THREE.Mesh>(null);
  const truckRef = useRef<THREE.Group>(null);
  const workersRef = useRef<THREE.Points>(null);

  const floorGroupRefs = useRef<Array<THREE.Group | null>>([]);
  const floorFillRefs = useRef<Array<THREE.Mesh | null>>([]);
  const floorEdgeRefs = useRef<Array<THREE.LineSegments | null>>([]);
  const floorColumnsRefs = useRef<Array<THREE.LineSegments | null>>([]);
  const floorMullionRefs = useRef<Array<THREE.LineSegments | null>>([]);
  const floorMepWaterRefs = useRef<Array<THREE.LineSegments | null>>([]);
  const floorMepElecRefs = useRef<Array<THREE.LineSegments | null>>([]);
  const floorRebarRefs = useRef<Array<THREE.LineSegments | null>>([]);
  const floorScafRefs = useRef<Array<THREE.LineSegments | null>>([]);
  const floorLerpRef = useRef<number[]>(Array(8).fill(0));
  const elapsedRef = useRef(0);

  const [colors, setColors] = useState<ThemeColors>(() => ({
    steel: new THREE.Color("#1f4e79"),
    signal: new THREE.Color("#ef6b1e"),
    ink: new THREE.Color("#0f1e2d"),
    ink2: new THREE.Color("#4a5865"),
    rule: new THREE.Color("#cfcdc6"),
    paper2: new THREE.Color("#e4e2dc"),
    ok: new THREE.Color("#2e7d4f"),
  }));

  useEffect(() => {
    const sync = () => setColors(readThemeColors());
    sync();
    const obs = new MutationObserver(sync);
    obs.observe(document.documentElement, {
      attributes: true,
      attributeFilter: ["class", "data-theme"],
    });
    const mq = window.matchMedia("(prefers-color-scheme: dark)");
    mq.addEventListener("change", sync);
    return () => {
      obs.disconnect();
      mq.removeEventListener("change", sync);
    };
  }, []);

  const geometries = useMemo(() => {
    const box = new THREE.BoxGeometry(3, 0.92, 3);
    const edges = new THREE.EdgesGeometry(box);

    // Structural perimeter + mid-span columns & top/bottom slab rings
    const colPos: number[] = [];
    const colCoords = [-1.42, 0, 1.42];
    for (const x of colCoords) {
      for (const z of colCoords) {
        if (x === 0 && z === 0) continue; // core occupies center
        colPos.push(x, -0.46, z, x, 0.46, z);
      }
    }
    // Slab edge thickness bands
    for (const y of [-0.42, 0.42]) {
      colPos.push(
        -1.52, y, -1.52, 1.52, y, -1.52,
        1.52, y, -1.52, 1.52, y, 1.52,
        1.52, y, 1.52, -1.52, y, 1.52,
        -1.52, y, 1.52, -1.52, y, -1.52,
      );
    }
    const columns = new THREE.BufferGeometry();
    columns.setAttribute("position", new THREE.Float32BufferAttribute(colPos, 3));

    // Facade curtain-wall mullions + horizontal spandrel transoms
    const mullionPos: number[] = [];
    for (let k = -1.25; k <= 1.25; k += 0.5) {
      for (const s of [-1.5, 1.5]) {
        mullionPos.push(k, -0.46, s, k, 0.46, s, s, -0.46, k, s, 0.46, k);
      }
    }
    for (const y of [-0.15, 0.18]) {
      mullionPos.push(
        -1.5, y, -1.5, 1.5, y, -1.5,
        1.5, y, -1.5, 1.5, y, 1.5,
        1.5, y, 1.5, -1.5, y, 1.5,
        -1.5, y, 1.5, -1.5, y, -1.5,
      );
    }
    const mullions = new THREE.BufferGeometry();
    mullions.setAttribute(
      "position",
      new THREE.Float32BufferAttribute(mullionPos, 3),
    );

    // In-progress rebar cage + top tie bars
    const rebarPos: number[] = [];
    for (let a = 0; a < 4; a++) {
      for (let b = 0; b < 4; b++) {
        const x = -1.1 + a * 0.733;
        const z = -1.1 + b * 0.733;
        rebarPos.push(x, 0.2, z, x, 1.4, z);
      }
    }
    for (const z of [-1.1, 1.1]) {
      rebarPos.push(-1.1, 1.1, z, 1.1, 1.1, z);
    }
    const rebar = new THREE.BufferGeometry();
    rebar.setAttribute(
      "position",
      new THREE.Float32BufferAttribute(rebarPos, 3),
    );

    // MEP Layer 1: Chilled Water / HVAC Duct Loops + Risers
    const mepWaterPos: number[] = [];
    for (const z of [-0.95, 0, 0.95]) {
      mepWaterPos.push(-1.32, 0.22, z, 1.32, 0.22, z);
    }
    for (const x of [-0.95, 0.95]) {
      mepWaterPos.push(x, 0.22, -1.32, x, 0.22, 1.32);
    }
    // Vertical risers through core
    mepWaterPos.push(
      0.32, -0.46, 0.32, 0.32, 0.46, 0.32,
      -0.32, -0.46, 0.32, -0.32, 0.46, 0.32,
    );
    const mepWater = new THREE.BufferGeometry();
    mepWater.setAttribute(
      "position",
      new THREE.Float32BufferAttribute(mepWaterPos, 3),
    );

    // MEP Layer 2: Electrical Conduit Trays + Busbar Risers
    const mepElecPos: number[] = [];
    for (const z of [-0.55, 0.55]) {
      mepElecPos.push(-1.25, -0.05, z, 1.25, -0.05, z);
    }
    mepElecPos.push(
      -0.32, -0.46, -0.32, -0.32, 0.46, -0.32,
      0.32, -0.46, -0.32, 0.32, 0.46, -0.32,
    );
    const mepElec = new THREE.BufferGeometry();
    mepElec.setAttribute(
      "position",
      new THREE.Float32BufferAttribute(mepElecPos, 3),
    );

    const scaffold = buildLatticeGeometry(0.92, 3.55, 0.46);
    const coreBox = new THREE.BoxGeometry(1, 1, 1);
    const coreEdges = new THREE.EdgesGeometry(coreBox);
    const ground = new THREE.CircleGeometry(11, 64);
    const palletEdges = new THREE.EdgesGeometry(
      new THREE.BoxGeometry(0.8, 0.5, 0.8),
    );
    const craneMast = buildLatticeGeometry(12, 0.55, 1);
    const craneJib = buildLatticeGeometry(11, 0.5, 1.1);
    const craneTop = new THREE.BufferGeometry();
    craneTop.setAttribute(
      "position",
      new THREE.Float32BufferAttribute(
        [0, 0, 0, 0, 2.6, 0, 0, 2.6, 0, 8, 0, 0, 0, 2.6, 0, -3, 0, 0],
        3,
      ),
    );

    // Site Fence + Road + Road Dash Markings
    const fencePos: number[] = [
      -11, 0, 5.6, 11, 0, 5.6,
      -11, 0, 7, 11, 0, 7,
    ];
    for (let dx = -10; dx <= 10; dx += 2) {
      fencePos.push(dx, 0.01, 6.3, dx + 0.9, 0.01, 6.3);
    }
    for (let k = -5; k <= 5; k += 1.25) {
      for (const s of [-5, 5]) {
        fencePos.push(k, 0, s, k, 0.7, s, s, 0, k, s, 0.7, k);
      }
    }
    for (const y of [0.35, 0.7]) {
      fencePos.push(
        -5, y, -5, 5, y, -5,
        5, y, -5, 5, y, 5,
        5, y, 5, -5, y, 5,
        -5, y, 5, -5, y, -5,
      );
    }
    const fence = new THREE.BufferGeometry();
    fence.setAttribute(
      "position",
      new THREE.Float32BufferAttribute(fencePos, 3),
    );

    const truckBody = new THREE.EdgesGeometry(
      new THREE.BoxGeometry(1.5, 0.6, 0.7),
    );
    const truckCab = new THREE.EdgesGeometry(
      new THREE.BoxGeometry(0.6, 0.5, 0.7),
    );

    const workerPositions = new Float32Array(24);
    const workers = new THREE.BufferGeometry();
    workers.setAttribute(
      "position",
      new THREE.BufferAttribute(workerPositions, 3),
    );

    return {
      box,
      edges,
      columns,
      mullions,
      rebar,
      mepWater,
      mepElec,
      scaffold,
      coreBox,
      coreEdges,
      ground,
      palletEdges,
      craneMast,
      craneJib,
      craneTop,
      fence,
      truckBody,
      truckCab,
      workers,
    };
  }, []);

  const day = useSiteClockStore((s) => s.day);
  const decision = useSiteClockStore((s) => s.decision);
  const selectedFloor = useSiteClockStore((s) => s.selectedFloor);
  const explode = useSiteClockStore((s) => s.explode);
  const selectFloor = useSiteClockStore((s) => s.selectFloor);

  const leakOpen =
    day > LEAK_START_DAY && day < stopDayForDecision(decision);
  const topProgress = progress(day) * 8;
  const activeIdx = Math.min(7, Math.floor(topProgress));
  const spacing = 1 + explode * 0.45;

  useFrame((_, delta) => {
    elapsedRef.current += Math.min(delta, 0.05);
    const t = elapsedRef.current;

    const store = useSiteClockStore.getState();
    const curDay = store.day;
    const curDecision = store.decision;
    const curSelected = store.selectedFloor;
    const curLayers = store.layers;
    const curExplode = store.explode;

    const open =
      curDay > LEAK_START_DAY && curDay < stopDayForDecision(curDecision);
    const leakStartFloor = Math.floor(progress(LEAK_START_DAY) * 8);
    const top = progress(curDay) * 8;
    const sp = 1 + curExplode * 0.45;

    for (let i = 0; i < 8; i++) {
      const target = floorProgress(curDay, i);
      floorLerpRef.current[i] += (target - floorLerpRef.current[i]) * 0.15;
      const f = Math.max(floorLerpRef.current[i], 0.001);
      const w = i === 0 ? 1.55 : 1;

      const grp = floorGroupRefs.current[i];
      if (grp) {
        grp.visible = floorLerpRef.current[i] > 0.01;
        grp.scale.set(w, f, w);
        grp.position.y = i * sp + 0.46 * f;
      }

      const leaking =
        open && i >= leakStartFloor && floorLerpRef.current[i] > 0.01;
      const c =
        i === curSelected
          ? colors.ink
          : leaking
            ? colors.signal
            : floorLerpRef.current[i] > 0.98
              ? colors.steel
              : colors.ink2;

      const fill = floorFillRefs.current[i];
      if (fill) {
        const mat = fill.material as THREE.MeshBasicMaterial;
        mat.color.copy(c);
        // Dim facade fill slightly when MEP X-ray is active so internal runs stand out
        mat.opacity = leaking
          ? 0.3
          : curLayers.mep
            ? 0.07
            : curLayers.facade
              ? 0.2
              : 0.08;
      }
      const edge = floorEdgeRefs.current[i];
      if (edge) (edge.material as THREE.LineBasicMaterial).color.copy(c);

      const col = floorColumnsRefs.current[i];
      if (col) (col.material as THREE.LineBasicMaterial).color.copy(c);

      const mul = floorMullionRefs.current[i];
      if (mul) {
        mul.visible = curLayers.facade;
        (mul.material as THREE.LineBasicMaterial).color.copy(c);
      }

      const mepW = floorMepWaterRefs.current[i];
      if (mepW) {
        mepW.visible = curLayers.mep && floorLerpRef.current[i] > 0.55;
        (mepW.material as THREE.LineBasicMaterial).color.copy(colors.steel);
      }
      const mepE = floorMepElecRefs.current[i];
      if (mepE) {
        mepE.visible = curLayers.mep && floorLerpRef.current[i] > 0.55;
        (mepE.material as THREE.LineBasicMaterial).color.copy(colors.ok);
      }

      const rb = floorRebarRefs.current[i];
      const scf = floorScafRefs.current[i];
      const inProg =
        floorLerpRef.current[i] > 0.01 && floorLerpRef.current[i] < 0.97;
      if (rb) {
        rb.visible = inProg;
        (rb.material as THREE.LineBasicMaterial).color.copy(colors.ink2);
      }
      if (scf) {
        scf.visible = inProg;
        (scf.material as THREE.LineBasicMaterial).color.copy(colors.ink2);
      }
    }

    if (coreRef.current) {
      coreRef.current.scale.y = Math.max(0.01, (top - 0.1) * sp);
      coreRef.current.position.y = (top * sp) / 2;
      (coreRef.current.material as THREE.LineBasicMaterial).color.copy(
        colors.steel,
      );
    }
    if (coreFillRef.current) {
      (coreFillRef.current.material as THREE.MeshBasicMaterial).color.copy(
        colors.steel,
      );
    }

    if (jibRef.current) {
      jibRef.current.rotation.y =
        -0.78 + (reducedMotion ? 0 : Math.sin(t * 0.2) * 0.45);
    }
    const drop = Math.max(2, 12 - top * sp - 1.3);
    if (trolleyRef.current) {
      trolleyRef.current.position.x =
        5.2 + (reducedMotion ? 0 : Math.sin(t * 0.35) * 1.4);
    }
    if (cableRef.current) {
      cableRef.current.scale.y = drop;
      cableRef.current.position.y = -drop / 2;
    }
    if (loadRef.current) {
      loadRef.current.position.y = -drop - 0.3;
    }

    if (!draggingRef.current) {
      yawRef.current += velRef.current;
      velRef.current *= 0.93;
      if (!reducedMotion && Math.abs(velRef.current) < 0.002) {
        yawRef.current += 0.0025;
      }
    }
    if (rootRef.current) {
      rootRef.current.rotation.y = yawRef.current;
    }

    const ai = Math.min(7, Math.floor(top));
    if (workersRef.current) {
      workersRef.current.visible = curLayers.crew;
      const attr = workersRef.current.geometry.getAttribute(
        "position",
      ) as THREE.BufferAttribute;
      const arr = attr.array as Float32Array;
      for (let k = 0; k < 8; k++) {
        const a = (reducedMotion ? 0 : t * (0.4 + k * 0.07)) + k * 0.8;
        arr[k * 3] = Math.cos(a) * 1.35;
        arr[k * 3 + 1] = ai * sp + floorLerpRef.current[ai] * 0.92 + 0.12;
        arr[k * 3 + 2] = Math.sin(a) * 1.35;
      }
      attr.needsUpdate = true;
    }

    if (truckRef.current) {
      truckRef.current.visible = curLayers.crew;
      const nearest = Math.min(...DELIVERY_DAYS.map((d) => Math.abs(curDay - d)));
      truckRef.current.position.set(11 - 7 * clamp(1 - nearest / 3.5), 0, 6.3);
    }
  });

  const pallets: Array<[number, number, number]> = [
    [3.6, 0.25, 2.6],
    [4.5, 0.25, 1.8],
    [3.9, 0.75, 2.4],
    [-4.2, 0.25, 3.2],
  ];

  return (
    <group ref={rootRef}>
      {/* Ground & Grid */}
      <mesh
        geometry={geometries.ground}
        rotation={[-Math.PI / 2, 0, 0]}
        position={[0, -0.03, 0]}
      >
        <meshBasicMaterial
          color={colors.paper2}
          transparent
          opacity={0.55}
        />
      </mesh>
      <gridHelper args={[22, 22, 0x7a8c9c, 0x7a8c9c]} />

      {/* Site Fence & Road */}
      <lineSegments geometry={geometries.fence}>
        <lineBasicMaterial color={colors.ink2} />
      </lineSegments>

      {/* Material Pallets */}
      {pallets.map((pos, idx) => (
        <lineSegments key={idx} geometry={geometries.palletEdges} position={pos}>
          <lineBasicMaterial color={colors.signal} />
        </lineSegments>
      ))}

      {/* Central Core */}
      <lineSegments ref={coreRef} geometry={geometries.coreEdges}>
        <lineBasicMaterial color={colors.steel} />
        <mesh ref={coreFillRef} geometry={geometries.coreBox}>
          <meshBasicMaterial
            color={colors.steel}
            transparent
            opacity={0.12}
            depthWrite={false}
          />
        </mesh>
      </lineSegments>

      {/* 8 Floors / Work Packages */}
      {WORK_PACKAGES.map((pkg, i) => (
        <group
          key={pkg.id}
          ref={(el) => {
            floorGroupRefs.current[i] = el;
          }}
        >
          <mesh
            geometry={geometries.box}
            ref={(el) => {
              floorFillRefs.current[i] = el;
            }}
            onClick={(e) => {
              e.stopPropagation();
              selectFloor(i);
            }}
          >
            <meshBasicMaterial
              color={colors.steel}
              transparent
              opacity={0.16}
              depthWrite={false}
            />
          </mesh>
          <lineSegments
            geometry={geometries.edges}
            ref={(el) => {
              floorEdgeRefs.current[i] = el;
            }}
          >
            <lineBasicMaterial color={colors.steel} />
          </lineSegments>
          <lineSegments
            geometry={geometries.columns}
            ref={(el) => {
              floorColumnsRefs.current[i] = el;
            }}
          >
            <lineBasicMaterial color={colors.steel} transparent opacity={0.85} />
          </lineSegments>
          <lineSegments
            geometry={geometries.mullions}
            ref={(el) => {
              floorMullionRefs.current[i] = el;
            }}
          >
            <lineBasicMaterial color={colors.steel} transparent opacity={0.55} />
          </lineSegments>
          <lineSegments
            geometry={geometries.rebar}
            ref={(el) => {
              floorRebarRefs.current[i] = el;
            }}
          >
            <lineBasicMaterial color={colors.ink2} />
          </lineSegments>
          <lineSegments
            geometry={geometries.scaffold}
            position={[0, -0.46, 0]}
            ref={(el) => {
              floorScafRefs.current[i] = el;
            }}
          >
            <lineBasicMaterial color={colors.ink2} />
          </lineSegments>
          <lineSegments
            geometry={geometries.mepWater}
            ref={(el) => {
              floorMepWaterRefs.current[i] = el;
            }}
          >
            <lineBasicMaterial color={colors.steel} />
          </lineSegments>
          <lineSegments
            geometry={geometries.mepElec}
            ref={(el) => {
              floorMepElecRefs.current[i] = el;
            }}
          >
            <lineBasicMaterial color={colors.ok} />
          </lineSegments>
        </group>
      ))}

      {/* Tower Crane */}
      <group position={[-3.6, 0, -3.6]}>
        <lineSegments geometry={geometries.craneMast}>
          <lineBasicMaterial color={colors.signal} />
        </lineSegments>
        <group ref={jibRef} position={[0, 12, 0]}>
          <lineSegments
            geometry={geometries.craneJib}
            rotation={[0, 0, -Math.PI / 2]}
            position={[-3, 0, 0]}
          >
            <lineBasicMaterial color={colors.signal} />
          </lineSegments>
          <lineSegments geometry={geometries.craneTop}>
            <lineBasicMaterial color={colors.signal} />
          </lineSegments>
          <mesh position={[-2.6, -0.2, 0]}>
            <boxGeometry args={[1.3, 0.9, 0.9]} />
            <meshBasicMaterial color={colors.ink2} />
          </mesh>
          <group ref={trolleyRef}>
            <mesh ref={cableRef}>
              <boxGeometry args={[0.05, 1, 0.05]} />
              <meshBasicMaterial color={colors.ink2} />
            </mesh>
            <mesh ref={loadRef}>
              <boxGeometry args={[0.9, 0.6, 0.9]} />
              <meshBasicMaterial color={colors.signal} />
            </mesh>
          </group>
        </group>
      </group>

      {/* Crew Dots */}
      <points
        ref={workersRef}
        geometry={geometries.workers}
        frustumCulled={false}
      >
        <pointsMaterial size={0.22} color={colors.ink} />
      </points>

      {/* Delivery Truck */}
      <group ref={truckRef}>
        <lineSegments geometry={geometries.truckBody} position={[-0.3, 0.3, 0]}>
          <lineBasicMaterial color={colors.signal} />
        </lineSegments>
        <lineSegments geometry={geometries.truckCab} position={[0.75, 0.25, 0]}>
          <lineBasicMaterial color={colors.signal} />
        </lineSegments>
      </group>

      {/* Floating Pins (drei Html) */}
      {leakOpen && (
        <Html position={[-1.9, activeIdx * spacing + 0.9, 1.6]} center>
          <div className="cc-pin-alert pointer-events-none whitespace-nowrap rounded-[3px] bg-[var(--cc-signal)] px-2 py-0.5 font-mono text-[0.72rem] font-medium text-[var(--cc-on-signal)]">
            ALERT-01
          </div>
        </Html>
      )}

      {selectedFloor >= 0 && floorProgress(day, selectedFloor) > 0.01 && (
        <Html position={[1.9, selectedFloor * spacing + 0.5, 0]} center>
          <div className="pointer-events-none whitespace-nowrap rounded-[3px] bg-[var(--cc-ink)] px-2 py-0.5 font-mono text-[0.72rem] font-medium text-[var(--cc-paper)]">
            {packages[selectedFloor]}
          </div>
        </Html>
      )}
    </group>
  );
}

interface TowerCanvasProps {
  content: LandingContent["hero"];
  reducedMotion: boolean;
}

export default function TowerCanvas({
  content,
  reducedMotion,
}: TowerCanvasProps) {
  const containerRef = useRef<HTMLDivElement>(null);
  const yawRef = useRef(0.7);
  const velRef = useRef(0);
  const draggingRef = useRef(false);
  const lastXRef = useRef<number | null>(null);

  const [webglSupported] = useState(() => {
    if (typeof document === "undefined") return true;
    try {
      const canvas = document.createElement("canvas");
      return Boolean(
        canvas.getContext("webgl2") ||
          canvas.getContext("webgl") ||
          canvas.getContext("experimental-webgl"),
      );
    } catch {
      return false;
    }
  });
  const [inView, setInView] = useState(true);
  const [tabVisible, setTabVisible] = useState(true);

  const selectedFloor = useSiteClockStore((s) => s.selectedFloor);
  const selectFloor = useSiteClockStore((s) => s.selectFloor);
  const stepFloor = useSiteClockStore((s) => s.stepFloor);
  const day = useSiteClockStore((s) => s.day);
  const decision = useSiteClockStore((s) => s.decision);

  useEffect(() => {
    const el = containerRef.current;
    if (!el || typeof IntersectionObserver === "undefined") return;
    const io = new IntersectionObserver(
      ([entry]) => setInView(entry.isIntersecting),
      { threshold: 0.05 },
    );
    io.observe(el);
    return () => io.disconnect();
  }, []);

  useEffect(() => {
    const onVis = () => setTabVisible(!document.hidden);
    document.addEventListener("visibilitychange", onVis);
    return () => document.removeEventListener("visibilitychange", onVis);
  }, []);

  const handleKeyDown = (e: React.KeyboardEvent) => {
    if (e.key === "ArrowUp") {
      e.preventDefault();
      stepFloor(1);
    } else if (e.key === "ArrowDown") {
      e.preventDefault();
      stepFloor(-1);
    }
  };

  if (!webglSupported) {
    return (
      <div
        className="flex flex-1 flex-col gap-3 p-4"
        role="region"
        aria-label={content.towerTitle}
      >
        <p className="m-0 text-sm font-semibold text-[var(--cc-ink)]">
          {content.noWebglTitle}
        </p>
        <p className="m-0 text-xs text-[var(--cc-ink-2)]">
          {content.noWebglBody}
        </p>
        <div className="grid grid-cols-2 gap-1.5">
          {WORK_PACKAGES.map((pkg, i) => {
            const pct = Math.round(floorProgress(day, i) * 100);
            const leaking = isFloorLeaking(day, i, decision);
            const active = selectedFloor === i;
            return (
              <button
                key={pkg.id}
                type="button"
                aria-pressed={active}
                onClick={() => selectFloor(i)}
                className={`rounded-[5px] border px-2.5 py-2 text-start text-xs transition-colors ${
                  active
                    ? "border-[var(--cc-ink)] bg-[var(--cc-paper-2)]"
                    : "border-[var(--cc-rule)] bg-[var(--cc-surface)]"
                }`}
              >
                <div className="font-semibold">
                  {i + 1} · {content.packages[i]}
                </div>
                <div
                  className="font-mono text-[0.72rem]"
                  style={{
                    color: leaking ? "var(--cc-signal-text)" : "var(--cc-ink-2)",
                  }}
                >
                  {pct}%
                </div>
              </button>
            );
          })}
        </div>
      </div>
    );
  }

  return (
    <div
      ref={containerRef}
      tabIndex={0}
      role="application"
      aria-label={content.towerTitle}
      onKeyDown={handleKeyDown}
      onPointerDown={(e) => {
        lastXRef.current = e.clientX;
        draggingRef.current = true;
      }}
      onPointerMove={(e) => {
        if (lastXRef.current === null) return;
        const dx = e.clientX - lastXRef.current;
        lastXRef.current = e.clientX;
        velRef.current = dx * 0.008;
        yawRef.current += velRef.current;
      }}
      onPointerUp={() => {
        lastXRef.current = null;
        draggingRef.current = false;
      }}
      onPointerLeave={() => {
        lastXRef.current = null;
        draggingRef.current = false;
      }}
      className="relative flex-1 cursor-grab touch-pan-y select-none active:cursor-grabbing"
    >
      <Canvas
        dpr={[1, 2]}
        frameloop={inView && tabVisible ? "always" : "never"}
        camera={{ fov: 36, position: [0, 8, 22], near: 0.1, far: 100 }}
        onCreated={({ camera }) => {
          camera.lookAt(0, 4.9, 0);
        }}
        gl={{ antialias: true, alpha: true }}
      >
        <TowerScene
          packages={content.packages}
          reducedMotion={reducedMotion}
          yawRef={yawRef}
          velRef={velRef}
          draggingRef={draggingRef}
        />
      </Canvas>
    </div>
  );
}
