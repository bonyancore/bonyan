"use client";

import * as React from "react";
import { cn } from "@/lib/utils";

export interface TabsProps {
  value: string;
  onValueChange: (value: string) => void;
  label?: string;
  className?: string;
  children: React.ReactNode;
}

export function Tabs({ value, onValueChange, label, className, children }: TabsProps) {
  const ref = React.useRef<HTMLDivElement>(null);

  const handleKeyDown = (event: React.KeyboardEvent<HTMLDivElement>) => {
    const tabs = Array.from(
      ref.current?.querySelectorAll<HTMLButtonElement>('[role="tab"]:not([disabled])') ?? [],
    );
    const index = tabs.findIndex((tab) => tab.dataset.value === value);
    if (index < 0 || tabs.length === 0) return;

    let next = index;
    if (event.key === "ArrowHome") {
      next = 0;
    } else if (event.key === "ArrowEnd") {
      next = tabs.length - 1;
    } else if (event.key === "ArrowRight" || event.key === "ArrowLeft") {
      const forward = event.key === "ArrowRight";
      const rtl = ref.current ? getComputedStyle(ref.current).direction === "rtl" : false;
      const step = forward !== rtl ? 1 : -1;
      next = (index + step + tabs.length) % tabs.length;
    } else {
      return;
    }

    const target = tabs[next];
    event.preventDefault();
    target.focus();
    if (target.dataset.value) onValueChange(target.dataset.value);
  };

  return (
    <div
      ref={ref}
      role="tablist"
      aria-label={label}
      onKeyDown={handleKeyDown}
      className={cn(
        "flex gap-1 overflow-x-auto border-b border-border",
        className,
      )}
    >
      {children}
    </div>
  );
}

export interface TabProps {
  value: string;
  label: string;
}

export function Tab({ value, label }: TabProps) {
  const { active, select } = React.useContext(TabContext);
  const selected = active === value;
  return (
    <button
      type="button"
      role="tab"
      data-value={value}
      aria-selected={selected}
      tabIndex={selected ? 0 : -1}
      onClick={() => select(value)}
      className={cn(
        "relative shrink-0 px-4 py-2.5 text-ui font-medium transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring",
        selected
          ? "text-foreground after:absolute after:inset-x-2 after:inset-y-0 after:border-b-2 after:border-primary"
          : "text-muted-foreground hover:text-foreground",
      )}
    >
      {label}
    </button>
  );
}

const TabContext = React.createContext<{ active: string; select: (value: string) => void }>({
  active: "",
  select: () => {},
});

export function TabProvider({
  value,
  onValueChange,
  children,
}: {
  value: string;
  onValueChange: (value: string) => void;
  children: React.ReactNode;
}) {
  return <TabContext.Provider value={{ active: value, select: onValueChange }}>{children}</TabContext.Provider>;
}
