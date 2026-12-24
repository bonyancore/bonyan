"use client";

import * as React from "react";
import * as Dialog from "@radix-ui/react-dialog";
import { ArrowRight, Search } from "lucide-react";
import { useTranslations } from "next-intl";
import { useRouter } from "@/i18n/navigation";
import { cn } from "@/lib/utils";
import { useVisibleNavItems } from "./use-visible-nav";

export interface CommandMenuProps {
  className?: string;
}

export function CommandMenu({ className }: CommandMenuProps) {
  const t = useTranslations("topbar");
  const navT = useTranslations("nav");
  const router = useRouter();
  const items = useVisibleNavItems();

  const [open, setOpen] = React.useState(false);
  const [query, setQuery] = React.useState("");
  const [activeIndex, setActiveIndex] = React.useState(0);
  const inputRef = React.useRef<HTMLInputElement>(null);

  const handleOpenChange = React.useCallback((next: boolean) => {
    if (next) {
      setQuery("");
      setActiveIndex(0);
    }
    setOpen(next);
  }, []);

  React.useEffect(() => {
    const handler = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        handleOpenChange(!open);
      }
    };
    window.addEventListener("keydown", handler);
    return () => window.removeEventListener("keydown", handler);
  }, [open, handleOpenChange]);

  const filtered = React.useMemo(() => {
    const needle = query.trim().toLowerCase();
    if (!needle) {
      return items;
    }
    return items.filter((item) => {
      const label = navT(item.key).toLowerCase();
      return label.includes(needle) || item.href.toLowerCase().includes(needle);
    });
  }, [items, query, navT]);

  const clampedActive =
    filtered.length === 0 ? 0 : Math.min(activeIndex, filtered.length - 1);

  const select = React.useCallback(
    (href: string) => {
      setOpen(false);
      router.push(href);
    },
    [router],
  );

  const onKeyDown = (event: React.KeyboardEvent) => {
    if (event.key === "ArrowDown") {
      event.preventDefault();
      setActiveIndex((index) => Math.min(index + 1, Math.max(0, filtered.length - 1)));
    } else if (event.key === "ArrowUp") {
      event.preventDefault();
      setActiveIndex((index) => Math.max(index - 1, 0));
    } else if (event.key === "Enter") {
      event.preventDefault();
      const item = filtered[clampedActive];
      if (item) {
        select(item.href);
      }
    }
  };

  return (
    <Dialog.Root open={open} onOpenChange={handleOpenChange}>
      <Dialog.Trigger asChild>
        <button
          type="button"
          className={cn(
            "flex w-full items-center gap-2.5 text-start text-ink-600 focus-visible:outline-none",
            className,
          )}
        >
          <Search size={16} aria-hidden className="shrink-0" />
          <span className="hidden min-w-0 truncate text-sm sm:inline">{t("searchPlaceholder")}</span>
          <kbd className="num ms-auto hidden shrink-0 text-xs lg:inline">Ctrl K</kbd>
        </button>
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-50 bg-ink-950/40" />
        <Dialog.Content
          className="fixed start-1/2 top-[15%] z-50 w-[calc(100%-2rem)] max-w-lg -translate-x-1/2 rounded-lg border bg-card p-0 text-card-foreground shadow-lg outline-none rtl:translate-x-1/2"
          onKeyDown={onKeyDown}
          onOpenAutoFocus={(event) => {
            event.preventDefault();
            inputRef.current?.focus();
          }}
        >
          <Dialog.Title className="sr-only">{t("searchLabel")}</Dialog.Title>
          <div className="flex items-center gap-2 border-b px-3 py-2.5">
            <Search size={16} aria-hidden className="text-ink-600" />
            <input
              ref={inputRef}
              type="search"
              aria-label={t("searchLabel")}
              placeholder={t("searchPlaceholder")}
              value={query}
              onChange={(event) => setQuery(event.target.value)}
              className="w-full bg-transparent text-sm text-foreground outline-none placeholder:text-ink-600"
            />
            <kbd className="num text-xs text-ink-600">Esc</kbd>
          </div>
          <div className="max-h-80 overflow-auto p-1">
            {filtered.length === 0 ? (
              <p className="px-3 py-6 text-center text-sm text-muted-foreground">
                {t("commandNoResults")}
              </p>
            ) : (
              <ul role="listbox" aria-label={t("searchLabel")}>
                {filtered.map((item, index) => {
                  const Icon = item.icon;
                  const active = index === clampedActive;
                  return (
                    <li key={item.key} role="option" aria-selected={active}>
                      <button
                        type="button"
                        onMouseEnter={() => setActiveIndex(index)}
                        onClick={() => select(item.href)}
                        className={cn(
                          "flex w-full items-center gap-3 rounded-md px-3 py-2 text-start text-sm transition-colors",
                          active ? "bg-hover text-foreground" : "text-foreground hover:bg-hover",
                        )}
                      >
                        <Icon size={16} aria-hidden />
                        <span className="flex-1">{navT(item.key)}</span>
                        <ArrowRight size={14} aria-hidden className="text-ink-600 rtl:rotate-180" />
                      </button>
                    </li>
                  );
                })}
              </ul>
            )}
          </div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}