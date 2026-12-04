import { describe, expect, it } from "vitest";
import {
  CONNECT_ALERT_DAY,
  TODAY_FOUND_DAY,
  actualConnect,
  actualToday,
  floorProgress,
  formatMillions,
  isFloorLeaking,
  leak,
  planned,
  progress,
} from "./model";

describe("site-clock model", () => {
  it("computes leak of 0.72M when approved at day 36", () => {
    const leakK = leak(90, CONNECT_ALERT_DAY);
    expect(leakK).toBe(720);
    expect(formatMillions(leakK)).toBe("0.72");
  });

  it("computes leak of 4.32M when not approved (runs to day 66)", () => {
    const leakK = leak(90, TODAY_FOUND_DAY);
    expect(leakK).toBe(4320);
    expect(formatMillions(leakK)).toBe("4.32");
  });

  it("has zero leak at or before day 30", () => {
    expect(leak(0, CONNECT_ALERT_DAY)).toBe(0);
    expect(leak(30, CONNECT_ALERT_DAY)).toBe(0);
    expect(leak(30, TODAY_FOUND_DAY)).toBe(0);
  });

  it("matches actualConnect and actualToday at day 90", () => {
    const earned90 = 48000 * progress(90);
    expect(actualConnect(90, "approve")).toBeCloseTo(earned90 + 720, 5);
    expect(actualConnect(90, "keep")).toBeCloseTo(earned90 + 4320, 5);
    expect(actualToday(90)).toBeCloseTo(earned90 + 4320, 5);
  });

  it("planned reaches full 48,000k budget at day 90", () => {
    expect(planned(0)).toBe(0);
    expect(planned(90)).toBe(48000);
  });

  it("stops floor leaking once approved at day 36", () => {
    expect(isFloorLeaking(35, 2, null)).toBe(true);
    expect(isFloorLeaking(36, 2, "approve")).toBe(false);
    expect(isFloorLeaking(40, 2, "keep")).toBe(true);
    expect(floorProgress(90, 0)).toBe(1);
  });
});
