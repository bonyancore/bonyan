import { create } from "zustand";
import {
  CONNECT_ALERT_DAY,
  PROJECT_DAYS,
  type Decision,
} from "./model";

export interface LayerState {
  facade: boolean;
  mep: boolean;
  crew: boolean;
}

export interface SiteClockState {
  day: number;
  playing: boolean;
  decision: Decision;
  selectedFloor: number;
  layers: LayerState;
  explode: number;
  setDay: (day: number) => void;
  setPlaying: (playing: boolean) => void;
  togglePlay: () => void;
  decide: (decision: Exclude<Decision, null>) => void;
  tick: (dtSeconds: number) => void;
  selectFloor: (index: number) => void;
  stepFloor: (delta: number) => void;
  toggleLayer: (key: keyof LayerState) => void;
  setExplode: (value: number) => void;
}

export const useSiteClockStore = create<SiteClockState>((set, get) => ({
  day: 0,
  playing: false,
  decision: null,
  selectedFloor: -1,
  layers: { facade: true, mep: false, crew: true },
  explode: 0,

  setDay: (day) => {
    const clamped = Math.min(PROJECT_DAYS, Math.max(0, day));
    set((state) => ({
      day: clamped,
      playing: false,
      decision: clamped < CONNECT_ALERT_DAY ? null : state.decision,
    }));
  },

  setPlaying: (playing) => set({ playing }),

  togglePlay: () => {
    const { day, playing } = get();
    if (day >= PROJECT_DAYS) {
      set({ day: 0, decision: null, playing: true });
      return;
    }
    set({ playing: !playing });
  },

  decide: (decision) => {
    const { day } = get();
    set({
      decision,
      playing: day < PROJECT_DAYS,
    });
  },

  tick: (dtSeconds) => {
    const { playing, day, decision } = get();
    if (!playing) return;
    const prev = day;
    const next = Math.min(PROJECT_DAYS, prev + dtSeconds * 2.6);
    if (prev < CONNECT_ALERT_DAY && next >= CONNECT_ALERT_DAY && !decision) {
      set({ day: CONNECT_ALERT_DAY, playing: false });
      return;
    }
    if (next >= PROJECT_DAYS) {
      set({ day: PROJECT_DAYS, playing: false });
      return;
    }
    set({ day: next });
  },

  selectFloor: (index) =>
    set((state) => ({
      selectedFloor: state.selectedFloor === index ? -1 : index,
    })),

  stepFloor: (delta) =>
    set((state) => {
      if (state.selectedFloor < 0) {
        return { selectedFloor: delta > 0 ? 0 : 7 };
      }
      const next = (state.selectedFloor + delta + 8) % 8;
      return { selectedFloor: next };
    }),

  toggleLayer: (key) =>
    set((state) => ({
      layers: { ...state.layers, [key]: !state.layers[key] },
    })),

  setExplode: (value) =>
    set({ explode: Math.min(1, Math.max(0, value)) }),
}));
