import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import {
  broadcastLogout,
  cleanupLegacyAuthStorage,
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

  it("schedules proactive refresh at 80% of expiresIn without unhandled rejection", async () => {
    const onRefresh = vi.fn(async () => {
      throw new Error("boom");
    });
    const cleanup = scheduleProactiveRefresh(100, onRefresh);

    vi.advanceTimersByTime(79_999);
    expect(onRefresh).not.toHaveBeenCalled();

    vi.advanceTimersByTime(1);
    expect(onRefresh).toHaveBeenCalledTimes(1);
    cleanup();
  });

  it("broadcasts refreshed and logout signals without writing tokens to localStorage", () => {
    const listeners: ((event: MessageEvent) => void)[] = [];
    const posted: unknown[] = [];
    const closeSpy = vi.fn();

    class MockBroadcastChannel {
      addEventListener(_type: string, cb: (event: MessageEvent) => void) {
        listeners.push(cb);
      }
      removeEventListener(_type: string, cb: (event: MessageEvent) => void) {
        const idx = listeners.indexOf(cb);
        if (idx >= 0) listeners.splice(idx, 1);
      }
      postMessage(data: unknown) {
        posted.push(data);
        for (const cb of listeners) {
          cb({ data } as MessageEvent);
        }
      }
      close() {
        closeSpy();
      }
    }

    const storageMap = new Map<string, string>([["bonyan_auth_event", "legacy-token"]]);
    vi.stubGlobal("BroadcastChannel", MockBroadcastChannel);
    vi.stubGlobal("window", {
      localStorage: {
        getItem: (k: string) => storageMap.get(k) ?? null,
        setItem: (k: string, v: string) => storageMap.set(k, v),
        removeItem: (k: string) => storageMap.delete(k),
      },
    });

    const onRefreshed = vi.fn();
    const onLogout = vi.fn();
    const unsub = subscribeAuthEvents({ onRefreshed, onLogout });

    expect(storageMap.has("bonyan_auth_event")).toBe(false);

    clearCoordinatorState();
    expect(closeSpy).not.toHaveBeenCalled();

    broadcastLogout();
    expect(onLogout).toHaveBeenCalledTimes(1);
    expect(posted).toEqual([{ type: "logout" }]);
    expect(storageMap.has("bonyan_auth_event")).toBe(false);

    unsub();
    expect(closeSpy).toHaveBeenCalledTimes(1);
  });

  it("broadcasts refreshed signal without token payload", async () => {
    const listeners: ((event: MessageEvent) => void)[] = [];
    const posted: unknown[] = [];
    class MockBroadcastChannel {
      addEventListener(_type: string, cb: (event: MessageEvent) => void) {
        listeners.push(cb);
      }
      removeEventListener(_type: string, cb: (event: MessageEvent) => void) {
        const idx = listeners.indexOf(cb);
        if (idx >= 0) listeners.splice(idx, 1);
      }
      postMessage(data: unknown) {
        posted.push(data);
        for (const cb of listeners) {
          cb({ data } as MessageEvent);
        }
      }
      close() {}
    }
    vi.stubGlobal("BroadcastChannel", MockBroadcastChannel);

    const onRefreshed = vi.fn();
    const onLogout = vi.fn();
    const unsub = subscribeAuthEvents({ onRefreshed, onLogout });

    await runCoordinatedSessionRefresh(async () => ({
      accessToken: "secret-jwt",
      expiresIn: 900,
    }));

    expect(posted).toEqual([{ type: "refreshed" }]);
    expect(onRefreshed).toHaveBeenCalledTimes(1);
    unsub();
  });

  it("removes legacy auth event key on cleanup", () => {
    const removeItem = vi.fn();
    vi.stubGlobal("window", { localStorage: { removeItem } });
    cleanupLegacyAuthStorage();
    expect(removeItem).toHaveBeenCalledWith("bonyan_auth_event");
  });
});
