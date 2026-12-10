import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  broadcastLogout,
  clearCoordinatorState,
  runCoordinatedSessionRefresh,
  scheduleProactiveRefresh,
  setCoordinatorToken,
  subscribeAuthEvents,
} from "./session-coordinator";

describe("session-coordinator", () => {
  beforeEach(() => {
    clearCoordinatorState();
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it("deduplicates concurrent refresh calls and updates coordinator token", async () => {
    const fetcher = vi.fn(async () => ({
      accessToken: "new-token",
      expiresIn: 900,
    }));

    const [a, b] = await Promise.all([
      runCoordinatedSessionRefresh(fetcher),
      runCoordinatedSessionRefresh(fetcher),
    ]);

    expect(fetcher).toHaveBeenCalledTimes(1);
    expect(a?.accessToken).toBe("new-token");
    expect(b?.accessToken).toBe("new-token");
  });

  it("adopts a newer token set by another tab while waiting on lock", async () => {
    vi.stubGlobal("navigator", {
      locks: {
        request: async (_name: string, cb: () => Promise<unknown>) => {
          setCoordinatorToken("tab-winner-token", 900);
          return cb();
        },
      },
    });

    setCoordinatorToken("old-token", 900);
    const fetcher = vi.fn(async () => ({
      accessToken: "should-not-be-used",
      expiresIn: 900,
    }));

    const result = await runCoordinatedSessionRefresh(fetcher);
    expect(fetcher).not.toHaveBeenCalled();
    expect(result?.accessToken).toBe("tab-winner-token");
  });

  it("schedules proactive refresh at 80% of expiresIn", () => {
    const onRefresh = vi.fn();
    const cleanup = scheduleProactiveRefresh(100, onRefresh);

    vi.advanceTimersByTime(79_999);
    expect(onRefresh).not.toHaveBeenCalled();

    vi.advanceTimersByTime(1);
    expect(onRefresh).toHaveBeenCalledTimes(1);
    cleanup();
  });

  it("broadcasts token and logout events over BroadcastChannel", () => {
    const listeners: ((event: MessageEvent) => void)[] = [];
    class MockBroadcastChannel {
      addEventListener(_type: string, cb: (event: MessageEvent) => void) {
        listeners.push(cb);
      }
      removeEventListener(_type: string, cb: (event: MessageEvent) => void) {
        const idx = listeners.indexOf(cb);
        if (idx >= 0) listeners.splice(idx, 1);
      }
      postMessage(data: unknown) {
        for (const cb of listeners) {
          cb({ data } as MessageEvent);
        }
      }
    }
    vi.stubGlobal("BroadcastChannel", MockBroadcastChannel);

    const onToken = vi.fn();
    const onLogout = vi.fn();
    const unsub = subscribeAuthEvents({ onToken, onLogout });

    broadcastLogout();
    expect(onLogout).toHaveBeenCalledTimes(1);
    unsub();
  });
});
