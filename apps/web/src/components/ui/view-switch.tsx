"use client";

import * as React from "react";
import { Calendar, Kanban, List, Table2 } from "lucide-react";
import { cn } from "@/lib/utils";

export type ViewMode = "board" | "list" | "table" | "calendar";

const VIEW_ICONS: Record<ViewMode, typeof Kanban> = {
  board: Kanban,
  list: List,
  table: Table2,
  calendar: Calendar,
};

export interface ViewSwitchOption {
  value: ViewMode;
  label: string;
}

export interface ViewSwitchProps {
  storageKey?: string;
  options: readonly ViewSwitchOption[];
  value: ViewMode;
  onChange: (value: ViewMode) => void;
  ariaLabel: string;
  className?: string;
}

export function usePersistedView(
  storageKey: string,
  allowed: readonly ViewMode[],
  defaultView: ViewMode,
): [ViewMode, (next: ViewMode) => void] {
  const fullKey = `bonyan.view.${storageKey}`;

  const subscribe = React.useCallback(
    (onStoreChange: () => void) => {
      const handleStorage = (event: StorageEvent) => {
        if (event.key === fullKey) {
          onStoreChange();
        }
      };
      window.addEventListener("storage", handleStorage);
      window.addEventListener(fullKey, onStoreChange);
      return () => {
        window.removeEventListener("storage", handleStorage);
        window.removeEventListener(fullKey, onStoreChange);
      };
    },
    [fullKey],
  );

  const getSnapshot = React.useCallback((): ViewMode => {
    try {
      const saved = window.localStorage.getItem(fullKey);
      if (saved && allowed.includes(saved as ViewMode)) {
        return saved as ViewMode;
      }
    } catch {
      void 0;
    }
    return defaultView;
  }, [fullKey, allowed, defaultView]);

  const getServerSnapshot = React.useCallback(
    (): ViewMode => defaultView,
    [defaultView],
  );

  const view = React.useSyncExternalStore(
    subscribe,
    getSnapshot,
    getServerSnapshot,
  );

  const setView = React.useCallback(
    (next: ViewMode) => {
      try {
        window.localStorage.setItem(fullKey, next);
      } catch {
        void 0;
      }
      window.dispatchEvent(new Event(fullKey));
    },
    [fullKey],
  );

  return [view, setView];
}

export function ViewSwitch({
  options,
  value,
  onChange,
  ariaLabel,
  className,
}: ViewSwitchProps) {
  if (options.length <= 1) {
    return null;
  }

  return (
    <div
      role="tablist"
      aria-label={ariaLabel}
      className={cn(
        "inline-flex items-center gap-0.5 rounded-md bg-segment p-0.5",
        className,
      )}
    >
      {options.map((option) => {
        const Icon = VIEW_ICONS[option.value];
        const active = value === option.value;
        return (
          <button
            key={option.value}
            type="button"
            role="tab"
            aria-selected={active}
            onClick={() => onChange(option.value)}
            className={cn(
              "inline-flex h-8 items-center gap-1.5 rounded-sm px-3 text-caption font-medium text-ink-700 transition-colors hover:text-foreground",
              active && "bg-card font-semibold text-foreground shadow-hair",
            )}
          >
            <Icon className="size-3.5 shrink-0" aria-hidden />
            <span>{option.label}</span>
          </button>
        );
      })}
    </div>
  );
}
