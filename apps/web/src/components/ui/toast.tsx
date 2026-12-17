"use client";

import * as React from "react";
import { useTranslations } from "next-intl";
import { X } from "lucide-react";
import { cn } from "@/lib/utils";

export type ToastTone = "ok" | "info" | "warn" | "danger";

export interface ToastItem {
  id: string;
  message: string;
  tone: ToastTone;
}

interface ToastContextValue {
  push: (message: string, tone?: ToastTone) => void;
  dismiss: (id: string) => void;
}

const ToastContext = React.createContext<ToastContextValue | null>(null);

const TONE_CLASSES: Record<ToastTone, string> = {
  ok: "bg-ok-100 text-ok-800 border-s-4 border-ok-600",
  info: "bg-info-100 text-info-900 border-s-4 border-info-700",
  warn: "bg-warn-100 text-warn-900 border-s-4 border-warn-700",
  danger: "bg-danger-100 text-danger-900 border-s-4 border-danger-700",
};

export function ToastProvider({ children }: { children: React.ReactNode }) {
  const t = useTranslations("common");
  const [items, setItems] = React.useState<ToastItem[]>([]);

  const dismiss = React.useCallback((id: string) => {
    setItems((prev) => prev.filter((item) => item.id !== id));
  }, []);

  const push = React.useCallback(
    (message: string, tone: ToastTone = "info") => {
      const id =
        typeof crypto !== "undefined" && typeof crypto.randomUUID === "function"
          ? crypto.randomUUID()
          : `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`;
      setItems((prev) => [...prev, { id, message, tone }]);
      setTimeout(() => {
        dismiss(id);
      }, 5000);
    },
    [dismiss],
  );

  return (
    <ToastContext.Provider value={{ push, dismiss }}>
      {children}
      <div className="pointer-events-none fixed inset-x-4 bottom-4 z-[60] flex flex-col gap-2 sm:inset-x-auto sm:end-4 sm:w-full sm:max-w-sm">
        {items.map((item) => {
          const isAlert = item.tone === "danger" || item.tone === "warn";
          return (
            <div
              key={item.id}
              role={isAlert ? "alert" : "status"}
              className={cn(
                "pointer-events-auto flex items-center justify-between gap-3 rounded-md px-4 py-3 text-ui shadow-md",
                TONE_CLASSES[item.tone],
              )}
            >
              <span>{item.message}</span>
              <button
                type="button"
                aria-label={t("dismissNotification")}
                onClick={() => dismiss(item.id)}
                className="rounded p-1 opacity-75 hover:opacity-100 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-current"
              >
                <X className="size-4" aria-hidden />
              </button>
            </div>
          );
        })}
      </div>
    </ToastContext.Provider>
  );
}

export function useToast(): ToastContextValue {
  const ctx = React.useContext(ToastContext);
  if (!ctx) {
    throw new Error("useToast must be used within ToastProvider");
  }
  return ctx;
}
