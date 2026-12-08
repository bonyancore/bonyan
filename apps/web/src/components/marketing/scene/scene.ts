// Soft architectural model: rounded concrete, round columns, glass, baked contact shadow, one light thread.
// Loaded after first paint as a separate chunk. One renderer, four modes, no real-time shadows.
import * as THREE from "three";
import { mergeGeometries } from "three/examples/jsm/utils/BufferGeometryUtils.js";
import { RoundedBoxGeometry } from "three/examples/jsm/geometries/RoundedBoxGeometry.js";

export type SceneMode = "hero" | "system" | "loop" | "final";
export type HotspotKey = "slabB" | "yard" | "office" | "crane" | "road" | "top";

export interface SceneState {
  mode: SceneMode;
  explode: number;
  layer: number;
  stage: number;
  focus: string | null;
  yaw: number;
  tilt: number;
}

export interface BonyanSceneHandle {
  state: SceneState;
  render: (time: number, dt: number, slot: DOMRect, clip: { left: number; right: number; top: number; bottom: number }) => void;
  project: (p: THREE.Vector3, rect: DOMRect, dy?: number) => { x: number; y: number };
  anchors: Record<HotspotKey, THREE.Vector3>;
  layerOffset: (i: number) => number;
  layerPoint: (i: number) => THREE.Vector3;
  explodeNow: () => number;
  clear: () => void;
  dispose: () => void;
}

const V = (x: number, y: number, z: number) => new THREE.Vector3(x, y, z);
const FH = 1.5;

const LIGHT = {
  slab: 0xffffff,
  column: 0xdfe5ec,
  core: 0xc7d3e0,
  ground: 0xf3f4f5,
  base: 0xcdd6df,
  deck: 0xb7cbe0,
  navy: 0x1f4e79,
  ink: 0x2b4157,
  stock: 0xc9ced3,
  glass: 0x6f9fcd,
  ghost: 0x7f93a8,
} as const;

const DARK = {
  slab: 0x2d6196,
  column: 0x24507c,
  core: 0x1f4e79,
  ground: 0x15304b,
  base: 0x0f2438,
  deck: 0x2d6196,
  navy: 0x9db0c2,
  ink: 0x6d8aa8,
  stock: 0x3a668f,
  glass: 0xbfe0ff,
  ghost: 0x9db0c2,
} as const;

type PaletteKey = keyof typeof LIGHT;

const ANCHORS: Record<HotspotKey, THREE.Vector3> = {
  slabB: V(4, 5 * FH + 0.4, 1.5),
  yard: V(11, 1, 5),
  office: V(-11.6, 1.7, 3.4),
  crane: V(11.5, 13.2, -3),
  road: V(-4, 0.5, 9),
  top: V(-4, 7.8, -3),
};

interface CamSpec {
  az: number;
  el: number;
  w: number;
  h: number;
  t: [number, number, number];
}

const CAMS: CamSpec[] = [
  { az: 38, el: 34, w: 18, h: 13, t: [3, 7, 0] },
  { az: 52, el: 30, w: 19, h: 13, t: [-8, 2.5, 2] },
  { az: 18, el: 38, w: 30, h: 18, t: [-3, 2, 4] },
  { az: 58, el: 28, w: 18, h: 12, t: [-9, 2, 2] },
  { az: 44, el: 36, w: 18, h: 12, t: [8, 1.5, 5] },
  { az: 34, el: 46, w: 22, h: 16, t: [2, 6, 0] },
  { az: 62, el: 32, w: 25, h: 16, t: [-5, 3, 1] },
  { az: 40, el: 26, w: 22, h: 16, t: [1, 6.5, 0] },
  { az: 45, el: 30, w: 35, h: 22, t: [0, 5, 0] },
];

const FOCUS = ["slabB", "office", "road", "office", "yard", "slabB", "office", "slabB", "all"] as const;
const PATH = (["slabB", "office", "road", "office", "yard", "slabB", "office", "slabB", "top"] as const).map(
  (k) => ANCHORS[k],
);

function radial(inner: string, outer: string, size = 128): THREE.CanvasTexture {
  const c = document.createElement("canvas");
  c.width = c.height = size;
  const g = c.getContext("2d");
  if (g) {
    const r = g.createRadialGradient(size / 2, size / 2, 0, size / 2, size / 2, size / 2);
    r.addColorStop(0, inner);
    r.addColorStop(1, outer);
    g.fillStyle = r;
    g.fillRect(0, 0, size, size);
  }
  const t = new THREE.CanvasTexture(c);
  t.colorSpace = THREE.SRGBColorSpace;
  return t;
}

export function createScene(
  canvas: HTMLCanvasElement,
  { lowPower = false }: { lowPower?: boolean } = {},
): BonyanSceneHandle {
  const renderer = new THREE.WebGLRenderer({
    canvas,
    antialias: true,
    alpha: true,
    powerPreference: "high-performance",
  });
  const small = matchMedia("(max-width: 1100px)").matches;
  let ratio = Math.min(devicePixelRatio, lowPower ? 1 : small ? 1.5 : 2);
  renderer.setPixelRatio(ratio);
  const scene = new THREE.Scene();
  const camera = new THREE.OrthographicCamera(-1, 1, 1, -1, -200, 400);
  scene.add(new THREE.HemisphereLight(0xffffff, 0x8ea3ba, 1.9));
  const sun = new THREE.DirectionalLight(0xfff8ef, 1.35);
  sun.position.set(8, 15, 11);
  scene.add(sun);
  const fill = new THREE.DirectionalLight(0xcfe2ff, 0.45);
  fill.position.set(-10, 6, -4);
  scene.add(fill);

  const mats = {} as Record<PaletteKey, THREE.MeshLambertMaterial | THREE.MeshPhongMaterial | THREE.MeshBasicMaterial>;
  for (const k of Object.keys(LIGHT) as PaletteKey[]) {
    if (k !== "glass" && k !== "ghost") {
      mats[k] = new THREE.MeshLambertMaterial({ color: LIGHT[k] });
    }
  }
  mats.glass = new THREE.MeshPhongMaterial({
    color: LIGHT.glass,
    transparent: true,
    opacity: 0.28,
    shininess: 90,
    specular: 0xffffff,
    depthWrite: false,
  });
  mats.ghost = new THREE.MeshBasicMaterial({
    color: LIGHT.ghost,
    transparent: true,
    opacity: 0.12,
    depthWrite: false,
  });
  const ghostLine = new THREE.LineBasicMaterial({ color: LIGHT.ghost, transparent: true, opacity: 0.32 });

  function Part() {
    const bins: Partial<Record<PaletteKey, THREE.BufferGeometry[]>> = {};
    const add = (m: PaletteKey, g: THREE.BufferGeometry) => {
      const list = (bins[m] ??= []);
      list.push(g.index ? g.toNonIndexed() : g);
    };
    return {
      box(m: PaletteKey, x: number, y: number, z: number, w: number, h: number, d: number, r = 0.06) {
        const g =
          r > 0
            ? new RoundedBoxGeometry(w, h, d, 2, Math.min(r, w / 2.05, h / 2.05, d / 2.05))
            : new THREE.BoxGeometry(w, h, d);
        g.translate(x, y, z);
        add(m, g);
      },
      cyl(m: PaletteKey, x: number, y: number, z: number, r: number, h: number, seg = 14) {
        const g = new THREE.CylinderGeometry(r, r, h, seg);
        g.translate(x, y, z);
        add(m, g);
      },
      rod(m: PaletteKey, a: THREE.Vector3, b: THREE.Vector3, r = 0.04) {
        const d = b.clone().sub(a);
        const g = new THREE.CylinderGeometry(r, r, d.length(), 6);
        g.applyQuaternion(new THREE.Quaternion().setFromUnitVectors(V(0, 1, 0), d.normalize()));
        g.translate((a.x + b.x) / 2, (a.y + b.y) / 2, (a.z + b.z) / 2);
        add(m, g);
      },
      geo: add,
      build(parent?: THREE.Object3D) {
        const group = new THREE.Group();
        for (const [k, list] of Object.entries(bins) as [PaletteKey, THREE.BufferGeometry[]][]) {
          const merged = mergeGeometries(list);
          for (const g of list) g.dispose();
          if (!merged) continue;
          const mesh = new THREE.Mesh(merged, mats[k]);
          if (k === "glass") mesh.renderOrder = 2;
          group.add(mesh);
        }
        parent?.add(group);
        return group;
      },
    };
  }

  const XS = [-8, -4, 0, 4, 8];
  const ZS = [-5, 0, 5];
  const levels: THREE.Group[] = [];
  const ground = new THREE.Group();
  scene.add(ground);
  levels.push(ground);
  {
    const p = Part();
    p.box("base", 0, -0.75, 1, 30.4, 0.9, 20.4, 0.42);
    p.box("ground", 0, -0.34, 1, 30, 0.5, 20, 0.24);
    p.box("slab", 0, -0.05, 0, 17.4, 0.16, 11.4, 0.08);
    p.box("base", 0, -0.08, 9, 28.5, 0.02, 2.3, 0);
    for (let x = -13; x <= 13; x += 2) p.box("slab", x, -0.06, 9, 0.9, 0.02, 0.1, 0);
    p.build(ground);
  }
  const shadow = new THREE.Mesh(
    new THREE.PlaneGeometry(27, 19),
    new THREE.MeshBasicMaterial({
      map: radial("rgba(20,50,80,.34)", "rgba(20,50,80,0)"),
      transparent: true,
      depthWrite: false,
    }),
  );
  shadow.rotation.x = -Math.PI / 2;
  shadow.position.set(0.8, 0.04, 0.8);
  ground.add(shadow);

  const office = Part();
  office.box("slab", -11.6, 0.75, 3.4, 3.7, 1.35, 2.3, 0.3);
  office.box("navy", -11.6, 1.5, 3.4, 3.9, 0.18, 2.5, 0.09);
  office.box("navy", -10.8, 0.6, 4.55, 0.7, 1, 0.06, 0.03);
  office.box("deck", -12.45, 0.85, 4.55, 1.1, 0.5, 0.06, 0.03);
  office.build(ground);

  const yard = Part();
  for (let i = 0; i < 3; i++) {
    for (let j = 0; j < 2; j++) {
      yard.box("navy", 9.9 + i * 1.15, 0.1, 3.6 + j * 1.05, 0.95, 0.14, 0.85);
      for (let k = 0; k < 3 - ((i + j) % 2); k++) {
        yard.box("stock", 9.9 + i * 1.15, 0.31 + k * 0.27, 3.6 + j * 1.05, 0.88, 0.25, 0.78, 0.1);
      }
    }
  }
  for (const [x, z, r] of [
    [10.3, 6.5, 0.95],
    [12.3, 6.3, 0.7],
  ] as const) {
    const c = new THREE.ConeGeometry(r, r * 0.85, 28);
    c.translate(x, r * 0.42, z);
    yard.geo("stock", c);
  }
  for (let i = 0; i < 7; i++) {
    yard.rod("ink", V(9.9, 0.14 + (i % 2) * 0.1, 0.4 + i * 0.14), V(13.3, 0.14 + (i % 2) * 0.1, 0.4 + i * 0.14));
  }
  yard.build(ground);

  const crane = new THREE.Group();
  {
    const p = Part();
    const cx = 11.5;
    const cz = -3;
    const H = 13;
    const jy = H + 0.8;
    p.box("core", cx, 0.2, cz, 2, 0.4, 2, 0.18);
    for (const [dx, dz] of [
      [-0.3, -0.3],
      [0.3, -0.3],
      [0.3, 0.3],
      [-0.3, 0.3],
    ] as const) {
      p.rod("navy", V(cx + dx, 0.3, cz + dz), V(cx + dx, H, cz + dz), 0.06);
    }
    for (let y = 0.4; y < H - 0.8; y += 1.1) {
      p.rod("navy", V(cx - 0.3, y, cz + 0.3), V(cx + 0.3, y + 1.1, cz + 0.3), 0.03);
      p.rod("navy", V(cx + 0.3, y, cz - 0.3), V(cx + 0.3, y + 1.1, cz + 0.3), 0.03);
    }
    p.box("slab", cx, H + 0.35, cz, 1.05, 0.8, 1.05, 0.28);
    p.box("navy", cx - 4.3, jy, cz, 16.6, 0.2, 0.22, 0.1);
    p.box("core", cx + 3.4, jy - 0.35, cz, 1.2, 0.65, 0.85, 0.2);
    p.rod("ink", V(cx, jy, cz), V(cx, H + 2.5, cz), 0.07);
    p.rod("ink", V(cx, H + 2.5, cz), V(cx - 12, jy, cz), 0.022);
    p.rod("ink", V(cx, H + 2.5, cz), V(cx + 3.8, jy, cz), 0.022);
    p.build(crane);
  }
  const hook = new THREE.Group();
  {
    const p = Part();
    p.rod("ink", V(0, 0, 0), V(0, -3.2, 0), 0.02);
    p.cyl("navy", 0, -3.3, 0, 0.14, 0.24);
    p.rod("ink", V(0, -3.35, 0), V(-0.7, -3.75, 0), 0.018);
    p.rod("ink", V(0, -3.35, 0), V(0.7, -3.75, 0), 0.018);
    p.box("stock", 0, -3.95, 0, 1.6, 0.38, 0.8, 0.16);
    p.build(hook);
  }
  hook.position.set(3.5, 13.8, -3);
  crane.add(hook);
  ground.add(crane);

  const truck = new THREE.Group();
  {
    const p = Part();
    p.box("navy", 1.6, 0.8, 0, 1, 1.05, 1.2, 0.34);
    p.box("deck", 2.08, 0.98, 0, 0.1, 0.42, 0.95, 0.04);
    p.box("slab", -0.2, 0.46, 0, 2.5, 0.24, 1.2, 0.1);
    for (let i = 0; i < 3; i++) p.box("stock", -1.05 + i * 0.77, 0.85, 0, 0.68, 0.54, 0.92, 0.2);
    for (const x of [-1, -0.3, 1.6]) {
      for (const z of [-0.6, 0.6]) {
        const w = new THREE.CylinderGeometry(0.27, 0.27, 0.18, 18);
        w.rotateX(Math.PI / 2);
        w.translate(x, 0.22, z);
        p.geo("ink", w);
      }
    }
    p.build(truck);
  }
  truck.position.set(-13, -0.1, 9);
  ground.add(truck);

  function structure(
    g: THREE.Group,
    i: number,
    { glass, zoneB = true, front = false }: { glass: boolean; zoneB?: boolean; front?: boolean },
  ) {
    const y = i * FH;
    const mid = y - FH / 2 - 0.1;
    const p = Part();
    for (const x of XS) for (const z of ZS) p.cyl("column", x, mid, z, 0.17, FH - 0.16);
    p.box("slab", zoneB ? 0 : -4.1, y - 0.09, 0, zoneB ? 16.7 : 8.4, 0.21, 10.7, 0.1);
    p.box("core", -2, mid, -3.5, 2.3, FH - 0.18, 2.7, 0.22);
    if (glass) {
      for (let x = -7; x < 8; x += 2) p.box("glass", x, mid, -5.22, 1.9, FH - 0.24, 0.05, 0);
      for (let z = -4; z < 5; z += 2) p.box("glass", -8.22, mid, z, 0.05, FH - 0.24, 1.9, 0);
    }
    if (front) {
      for (let x = -7; x < 0; x += 2) p.box("glass", x, mid, 5.22, 1.9, FH - 0.24, 0.05, 0);
      for (let z = -4; z < 5; z += 2) p.box("glass", 8.22, mid, z, 0.05, FH - 0.24, 1.9, 0);
    }
    p.build(g);
  }

  for (let i = 1; i <= 5; i++) {
    const g = new THREE.Group();
    structure(g, i, { glass: i <= 4, front: i <= 2, zoneB: i < 5 });
    scene.add(g);
    levels.push(g);
  }

  const l5 = levels[5];
  const formwork = new THREE.Group();
  const poured = new THREE.Group();
  {
    const p = Part();
    const y = 5 * FH - 0.14;
    p.box("deck", 4.15, y, 0, 8.2, 0.1, 10.7, 0.04);
    for (let x = 0.9; x <= 8; x += 0.9) p.rod("navy", V(x, y + 0.12, -5), V(x, y + 0.12, 5), 0.018);
    for (let z = -4.8; z <= 5; z += 0.9) p.rod("navy", V(0.4, y + 0.14, z), V(7.9, y + 0.14, z), 0.018);
    for (let x = 2; x <= 6; x += 2) {
      for (let z = -3.7; z <= 4; z += 2.5) p.cyl("ink", x, y - 0.68, z, 0.04, 1.28, 8);
    }
    p.build(formwork);
    const q = Part();
    q.box("slab", 4.15, 5 * FH - 0.09, 0, 8.4, 0.21, 10.7, 0.1);
    q.build(poured);
    const s = Part();
    for (const x of XS) for (const z of ZS) s.cyl("column", x, 5 * FH + 0.28, z, 0.07, 0.56, 8);
    for (let x = -8; x <= 8; x += 2) s.cyl("column", x, 5 * FH + 0.36, 5.2, 0.035, 0.72, 8);
    s.rod("navy", V(-8, 5 * FH + 0.72, 5.2), V(8, 5 * FH + 0.72, 5.2), 0.04);
    s.build(l5);
    l5.add(formwork, poured);
  }

  const planned: Array<{ ghost: THREE.Group; solid: THREE.Group }> = [];
  for (let i = 6; i <= 10; i++) {
    const g = new THREE.Group();
    const ghost = new THREE.Group();
    const solid = new THREE.Group();
    const geo = new RoundedBoxGeometry(16.7, 0.18, 10.7, 2, 0.09);
    const plate = new THREE.Mesh(geo, mats.ghost);
    plate.position.y = i * FH - 0.09;
    const boxGeo = new THREE.BoxGeometry(16.7, 0.18, 10.7);
    const edge = new THREE.LineSegments(new THREE.EdgesGeometry(boxGeo), ghostLine);
    boxGeo.dispose();
    edge.position.copy(plate.position);
    ghost.add(plate, edge);
    structure(solid, i, { glass: true, front: true });
    solid.visible = false;
    g.add(ghost, solid);
    scene.add(g);
    levels.push(g);
    planned.push({ ghost, solid });
  }

  const cladding = [3, 4, 5].map((i) => {
    const p = Part();
    const mid = i * FH - FH / 2 - 0.1;
    for (let x = -7; x < 8; x += 2) p.box("glass", x, mid, 5.22, 1.9, FH - 0.24, 0.05, 0);
    for (let z = -4; z < 5; z += 2) p.box("glass", 8.22, mid, z, 0.05, FH - 0.24, 1.9, 0);
    return p.build(levels[i]);
  });

  const hiMat = new THREE.MeshBasicMaterial({
    color: 0x2f7fd0,
    transparent: true,
    opacity: 0.3,
    depthWrite: false,
  });
  const hi = (parent: THREE.Object3D, x: number, y: number, z: number, w: number, h: number, d: number) => {
    const m = new THREE.Mesh(new RoundedBoxGeometry(w, h, d, 3, Math.min(0.35, h / 2.05)), hiMat);
    m.position.set(x, y, z);
    m.visible = false;
    m.renderOrder = 3;
    parent.add(m);
    return m;
  };
  const highlights: Record<string, THREE.Mesh> = {
    slabB: hi(l5, 4.15, 5 * FH + 0.16, 0, 8.7, 0.5, 11),
    yard: hi(ground, 11.3, 0.8, 5, 4.6, 1.7, 4.6),
    office: hi(ground, -11.6, 0.85, 3.4, 4.3, 1.9, 2.9),
    road: hi(ground, 0, 0.06, 9, 28.6, 0.2, 2.4),
    crane: hi(ground, 11.5, 7, -3, 1.4, 14, 1.4),
  };
  const layerHi = levels
    .slice(0, 8)
    .map((g, i) => hi(g, 0, i === 0 ? 0.14 : i * FH - 0.06, 0, 17.2, 0.34, 11.2));

  const glowMap = radial("rgba(255,194,14,.9)", "rgba(255,194,14,0)");
  const glow = new THREE.SpriteMaterial({ map: glowMap, depthTest: false, transparent: true });
  const threadMat = new THREE.MeshBasicMaterial({ color: 0xffc20e });
  const haloMat = new THREE.MeshBasicMaterial({
    color: 0xffc20e,
    transparent: true,
    opacity: 0.2,
    depthWrite: false,
  });
  const thread = new THREE.Group();
  scene.add(thread);
  let curves: THREE.Curve<THREE.Vector3>[] = [];
  let pulses: THREE.Sprite[] = [];
  let key = "";
  const sprite = (s: number) => {
    const m = new THREE.Sprite(glow);
    m.scale.setScalar(s);
    m.renderOrder = 5;
    return m;
  };

  function setThread(points: THREE.Vector3[], k: string) {
    if (k === key) return;
    key = k;
    for (const c of [...thread.children]) {
      if (c instanceof THREE.Mesh) c.geometry.dispose();
      thread.remove(c);
    }
    curves = [];
    pulses = [];
    for (const p of points) {
      const dot = new THREE.Mesh(new THREE.SphereGeometry(0.22, 16, 12), threadMat);
      dot.position.copy(p);
      const h = sprite(1.3);
      h.position.copy(p);
      thread.add(h, dot);
    }
    for (let i = 1; i < points.length; i++) {
      const a = points[i - 1];
      const b = points[i];
      if (a.distanceTo(b) < 0.1) continue;
      const arc = Math.abs(a.x - b.x) + Math.abs(a.z - b.z) > 1;
      const mid = a.clone().add(b).multiplyScalar(0.5);
      if (arc) mid.y = Math.max(a.y, b.y) + 2.4;
      const curve = arc ? new THREE.QuadraticBezierCurve3(a, mid, b) : new THREE.LineCurve3(a, b);
      curves.push(curve);
      thread.add(
        new THREE.Mesh(new THREE.TubeGeometry(curve, 40, 0.07, 8), threadMat),
        new THREE.Mesh(new THREE.TubeGeometry(curve, 40, 0.2, 8), haloMat),
      );
    }
    pulses = curves.map(() => {
      const s = sprite(1.5);
      thread.add(s);
      return s;
    });
  }

  const state: SceneState = { mode: "hero", explode: 0, layer: 0, stage: 0, focus: null, yaw: 0, tilt: 0 };
  const cam = { az: 20, el: 40, w: 42, h: 28, t: V(0, 5, 0) };
  const reduced = matchMedia("(prefers-reduced-motion: reduce)");
  let explode = 0;
  let dark = false;
  let truckX = -13;
  let born: number | null = null;
  let instant = true;
  let slow = 0;
  let frames = 0;

  function palette(d: boolean) {
    if (d === dark) return;
    dark = d;
    const c = d ? DARK : LIGHT;
    for (const k of Object.keys(mats) as PaletteKey[]) mats[k].color.set(c[k]);
    ghostLine.color.set(c.ghost);
    (mats.glass as THREE.MeshPhongMaterial).opacity = d ? 0.16 : 0.28;
    shadow.visible = !d;
  }

  function goal(aspect: number): CamSpec {
    const m = state.mode;
    if (m === "system") {
      const e = state.explode;
      return { az: 45, el: 25, w: 24 + e * 2, h: 18 + e * 14, t: [0, 4 + e * 6.4, 0] };
    }
    if (m === "loop") return CAMS[state.stage] ?? CAMS[0];
    if (m === "final") return { az: 45 + state.yaw, el: 27, w: 32, h: 22, t: [0, 7, 0] };
    return { az: 42 + state.yaw, el: 29 + state.tilt, w: aspect < 1 ? 29 : 33, h: 20.5, t: [0.5, 6, 0] };
  }

  const tmp = V(0, 0, 0);
  function project(p: THREE.Vector3, rect: DOMRect, dy = 0) {
    tmp.copy(p).y += dy;
    tmp.project(camera);
    return {
      x: ((tmp.x + 1) / 2) * canvas.clientWidth - rect.left,
      y: ((1 - tmp.y) / 2) * canvas.clientHeight - rect.top,
    };
  }

  let sw = 0;
  let sh = 0;
  const ease = (x: number) => 1 - Math.pow(1 - x, 3);

  function render(
    time: number,
    dt: number,
    slot: DOMRect,
    clip: { left: number; right: number; top: number; bottom: number },
  ) {
    const w = canvas.clientWidth;
    const h = canvas.clientHeight;
    if (w !== sw || h !== sh) {
      sw = w;
      sh = h;
      renderer.setSize(w, h, false);
    }
    born ??= time;
    const still = reduced.matches;
    const k = still ? 1 : 1 - Math.exp(-dt * (instant ? 2.2 : 4.2));
    if (time - born > 1.8) instant = false;
    const m = state.mode;
    explode += ((m === "system" ? state.explode : 0) - explode) * k;
    palette(m === "final");
    const g = goal(slot.width / Math.max(1, slot.height));
    cam.az += (g.az - cam.az) * k;
    cam.el += (g.el - cam.el) * k;
    cam.w += (g.w - cam.w) * k;
    cam.h += (g.h - cam.h) * k;
    cam.t.lerp(V(...g.t), k);

    levels.forEach((lv, i) => {
      const t = still ? 1 : ease(Math.min(1, Math.max(0, (time - born! - i * 0.09) / 0.9)));
      lv.position.y = i * 2.35 * explode + (i ? (1 - t) * 7 : 0);
      lv.visible = t > 0.001 && (i < 8 || explode < 0.04);
    });

    planned.forEach((p) => {
      p.solid.visible = m === "final";
      p.ghost.visible = m !== "final";
    });
    cladding.forEach((c) => (c.visible = m === "final"));
    crane.visible = explode < 0.08 && m !== "final";
    const done = m === "final" || (m === "loop" && state.stage >= 7);
    poured.visible = done;
    formwork.visible = !done;
    layerHi.forEach((x, i) => (x.visible = m === "system" && explode > 0.25 && i === state.layer));
    const focus = m === "loop" ? FOCUS[state.stage] : m === "hero" ? state.focus : null;
    for (const [n, x] of Object.entries(highlights)) {
      x.visible = focus === n || (focus === "all" && n !== "road" && n !== "crane");
    }
    hiMat.opacity = still ? 0.3 : 0.24 + Math.sin(time * 2.4) * 0.09;

    const tg =
      m === "loop" ? (state.stage >= 4 ? 8.2 : state.stage >= 3 ? -5 : -13) : m === "final" ? 8.2 : -6;
    truckX += (tg - truckX) * (still ? 1 : 1 - Math.exp(-dt * 1.8));
    truck.position.x = truckX;
    truck.visible = explode < 0.5;
    if (!still) hook.position.x = 3.5 + Math.sin(time * 0.35) * 2.2;

    if (m === "system" && explode > 0.12) {
      setThread(
        Array.from({ length: 8 }, (_, i) => V(8.9, i * (FH + 2.35 * explode) + 0.1, 5.9)),
        "s" + Math.round(explode * 50),
      );
    } else if (m === "loop") {
      setThread(PATH.slice(0, state.stage + 1), "l" + state.stage);
    } else if (m === "final") {
      setThread([ANCHORS.office, ANCHORS.slabB, V(8, 15.2, 5), ANCHORS.yard, ANCHORS.road, ANCHORS.office], "f");
    }
    thread.visible = m === "loop" || m === "final" || (m === "system" && explode > 0.12);
    if (thread.visible) {
      pulses.forEach((s, i) => {
        s.visible = !still;
        curves[i].getPoint((time * 0.32 + i * 0.17) % 1, s.position);
      });
    }

    const ppu = 0.94 * Math.min(slot.width / cam.w, slot.height / cam.h);
    const cx = slot.left + slot.width / 2;
    const cy = slot.top + slot.height / 2;
    camera.left = -cx / ppu;
    camera.right = (sw - cx) / ppu;
    camera.top = cy / ppu;
    camera.bottom = -(sh - cy) / ppu;
    const az = THREE.MathUtils.degToRad(cam.az);
    const el = THREE.MathUtils.degToRad(cam.el);
    camera.position
      .set(Math.sin(az) * Math.cos(el), Math.sin(el), Math.cos(az) * Math.cos(el))
      .multiplyScalar(80)
      .add(cam.t);
    camera.lookAt(cam.t);
    camera.updateProjectionMatrix();
    camera.updateMatrixWorld();

    renderer.setScissorTest(false);
    renderer.clear();
    const x0 = Math.max(0, clip.left);
    const x1 = Math.min(sw, clip.right);
    const y0 = Math.max(0, clip.top);
    const y1 = Math.min(sh, clip.bottom);
    if (x1 <= x0 || y1 <= y0) return;
    renderer.setScissor(x0, sh - y1, x1 - x0, y1 - y0);
    renderer.setScissorTest(true);
    renderer.render(scene, camera);

    if (ratio > 1 && !still && time - born! > 3 && frames < 90) {
      frames++;
      if (dt > 0.034) slow++;
      if (frames === 90 && slow > 45) {
        ratio = 1;
        renderer.setPixelRatio(1);
        sw = 0;
      }
    }
  }

  return {
    state,
    render,
    project,
    anchors: ANCHORS,
    layerOffset: (i) => i * 2.35 * explode,
    layerPoint: (i) => V(-8.4, i === 0 ? 0 : i * FH, 5.4),
    explodeNow: () => explode,
    clear: () => {
      renderer.setScissorTest(false);
      renderer.clear();
    },
    dispose() {
      scene.traverse((o) => {
        if (o instanceof THREE.Mesh || o instanceof THREE.LineSegments) {
          o.geometry?.dispose();
          const m = o.material;
          if (Array.isArray(m)) m.forEach((mat) => mat.dispose());
          else m?.dispose();
        }
      });
      glowMap.dispose();
      glow.dispose();
      threadMat.dispose();
      haloMat.dispose();
      hiMat.dispose();
      ghostLine.dispose();
      renderer.dispose();
    },
  };
}
