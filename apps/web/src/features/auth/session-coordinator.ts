import type { AuthTokenResponse } from "./types";

const CHANNEL_NAME = "bonyan-auth";
const LOCK_NAME = "bonyan-refresh";
const STORAGE_LOCK_KEY = "bonyan_refresh_lock";
const STORAGE_EVENT_KEY = "bonyan_auth_event";
const LOCK_TTL_MS = 10_000;

export type AuthBroadcastMessage =
  | { type: "token"; accessToken: string; expiresAt: number }
  | { type: "logout" };

interface CoordinatorState {
  accessToken: string | null;
  expiresAt: number | null;
}

const state: CoordinatorState = {
  accessToken: null,
  expiresAt: null,
};

let inFlightLocal: Promise<AuthTokenResponse | null> | null = null;
let channel: BroadcastChannel | null = null;

function getChannel(): BroadcastChannel | null {
  if (typeof BroadcastChannel === "undefined") {
    return null;
  }
  if (!channel) {
    channel = new BroadcastChannel(CHANNEL_NAME);
  }
  return channel;
}

function postAuthMessage(message: AuthBroadcastMessage) {
  try {
    getChannel()?.postMessage(message);
  } catch {
    return;
  }
  try {
    if (typeof window !== "undefined" && window.localStorage) {
      window.localStorage.setItem(
        STORAGE_EVENT_KEY,
        JSON.stringify({ ...message, ts: Date.now() }),
      );
    }
  } catch {
    return;
  }
}

export function setCoordinatorToken(accessToken: string | null, expiresInSeconds = 900) {
  state.accessToken = accessToken;
  state.expiresAt = accessToken ? Date.now() + expiresInSeconds * 1000 : null;
}

export function clearCoordinatorState() {
  state.accessToken = null;
  state.expiresAt = null;
  try {
    channel?.close();
  } catch {
    void 0;
  }
  channel = null;
}

export function getCoordinatorExpiresAt(): number | null {
  return state.expiresAt;
}

async function withCrossTabLock<T>(fn: () => Promise<T>): Promise<T> {
  if (typeof navigator !== "undefined" && navigator.locks?.request) {
    return navigator.locks.request(LOCK_NAME, fn);
  }

  const owner = `${Date.now()}-${Math.random().toString(36).slice(2)}`;
  const startedAt = Date.now();

  while (Date.now() - startedAt < LOCK_TTL_MS) {
    try {
      const existingRaw = window.localStorage.getItem(STORAGE_LOCK_KEY);
      const existing = existingRaw ? (JSON.parse(existingRaw) as { owner: string; exp: number }) : null;
      if (!existing || existing.exp <= Date.now()) {
        window.localStorage.setItem(
          STORAGE_LOCK_KEY,
          JSON.stringify({ owner, exp: Date.now() + LOCK_TTL_MS }),
        );
        break;
      }
    } catch {
      return fn();
    }
    await new Promise((resolve) => setTimeout(resolve, 40));
  }

  try {
    return await fn();
  } finally {
    try {
      const currentRaw = window.localStorage.getItem(STORAGE_LOCK_KEY);
      const current = currentRaw ? (JSON.parse(currentRaw) as { owner: string }) : null;
      if (current?.owner === owner) {
        window.localStorage.removeItem(STORAGE_LOCK_KEY);
      }
    } catch {
      void 0;
    }
  }
}

export async function runCoordinatedSessionRefresh(
  fetcher: () => Promise<AuthTokenResponse | null>,
): Promise<AuthTokenResponse | null> {
  if (inFlightLocal) {
    return inFlightLocal;
  }

  const tokenBeforeLock = state.accessToken;

  inFlightLocal = withCrossTabLock(async () => {
    if (
      state.accessToken &&
      state.accessToken !== tokenBeforeLock &&
      state.expiresAt &&
      state.expiresAt > Date.now() + 10_000
    ) {
      return {
        accessToken: state.accessToken,
        expiresIn: Math.max(1, Math.floor((state.expiresAt - Date.now()) / 1000)),
      };
    }

    const result = await fetcher();
    if (!result?.accessToken) {
      clearCoordinatorState();
      return null;
    }

    const expiresIn = result.expiresIn ?? 900;
    const expiresAt = Date.now() + expiresIn * 1000;
    state.accessToken = result.accessToken;
    state.expiresAt = expiresAt;
    postAuthMessage({ type: "token", accessToken: result.accessToken, expiresAt });
    return result;
  }).finally(() => {
    inFlightLocal = null;
  });

  return inFlightLocal;
}

export function broadcastLogout() {
  clearCoordinatorState();
  postAuthMessage({ type: "logout" });
}

export function subscribeAuthEvents(handlers: {
  onToken: (accessToken: string, expiresAt: number) => void;
  onLogout: () => void;
}): () => void {
  const ch = getChannel();
  const handlePayload = (data: AuthBroadcastMessage | null | undefined) => {
    if (!data) {
      return;
    }
    if (data.type === "token") {
      state.accessToken = data.accessToken;
      state.expiresAt = data.expiresAt;
      handlers.onToken(data.accessToken, data.expiresAt);
    } else if (data.type === "logout") {
      clearCoordinatorState();
      handlers.onLogout();
    }
  };

  const onMessage = (event: MessageEvent<AuthBroadcastMessage>) => {
    handlePayload(event.data);
  };
  ch?.addEventListener("message", onMessage);

  const onStorage = (event: StorageEvent) => {
    if (event.key !== STORAGE_EVENT_KEY || !event.newValue) {
      return;
    }
    try {
      handlePayload(JSON.parse(event.newValue) as AuthBroadcastMessage);
    } catch {
      void 0;
    }
  };
  if (typeof window !== "undefined") {
    window.addEventListener("storage", onStorage);
  }

  return () => {
    ch?.removeEventListener("message", onMessage);
    if (typeof window !== "undefined") {
      window.removeEventListener("storage", onStorage);
    }
  };
}

export function scheduleProactiveRefresh(
  expiresInSeconds: number,
  onRefresh: () => void,
): () => void {
  const delayMs = Math.max(5_000, Math.floor(expiresInSeconds * 1000 * 0.8));
  const timer = setTimeout(() => {
    onRefresh();
  }, delayMs);

  const onVisibilityChange = () => {
    if (typeof document === "undefined" || document.visibilityState !== "visible") {
      return;
    }
    const exp = state.expiresAt;
    if (!exp || exp - Date.now() <= Math.floor(expiresInSeconds * 1000 * 0.2)) {
      onRefresh();
    }
  };

  if (typeof document !== "undefined") {
    document.addEventListener("visibilitychange", onVisibilityChange);
  }

  return () => {
    clearTimeout(timer);
    if (typeof document !== "undefined") {
      document.removeEventListener("visibilitychange", onVisibilityChange);
    }
  };
}
