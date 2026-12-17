"use client";

import { Search } from "lucide-react";
import { useTranslations } from "next-intl";
import { useEffect, useId, useRef, useState, type FormEvent, type KeyboardEvent } from "react";
import { useRouter } from "@/i18n/navigation";
import type { NavItemConfig } from "@/config/navigation";
import { cn } from "@/lib/utils";
import { useVisibleNavItems } from "./use-visible-nav";

export function SearchBox({ className }: { className?: string }) {
  const t = useTranslations("topbar");
  const tNav = useTranslations("nav");
  const router = useRouter();
  const visibleItems = useVisibleNavItems();
  const input = useRef<HTMLInputElement>(null);
  const listboxId = useId();
  const [query, setQuery] = useState("");
  const [open, setOpen] = useState(false);
  const [activeIndex, setActiveIndex] = useState(0);

  const normalized = query.trim().toLowerCase();
  const results: readonly NavItemConfig[] = normalized
    ? visibleItems.filter((item) => {
        const label = tNav(item.key).toLowerCase();
        return (
          label.includes(normalized) ||
          item.key.includes(normalized) ||
          item.href.toLowerCase().includes(normalized)
        );
      })
    : visibleItems;

  const isOpen = open && visibleItems.length > 0;
  const activeItem = isOpen ? results[activeIndex] : undefined;

  const go = (href: string) => {
    router.push(href);
    setQuery("");
    setOpen(false);
    setActiveIndex(0);
  };

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!isOpen) return;
    const target = activeItem ?? results[0];
    if (target) go(target.href);
  };

  const handleKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === "Escape") {
      event.preventDefault();
      setOpen(false);
      return;
    }
    if (!isOpen || results.length === 0) return;
    if (event.key === "ArrowDown") {
      event.preventDefault();
      setOpen(true);
      setActiveIndex((index) => (index + 1) % results.length);
    } else if (event.key === "ArrowUp") {
      event.preventDefault();
      setOpen(true);
      setActiveIndex((index) => (index - 1 + results.length) % results.length);
    }
  };

  useEffect(() => {
    const focusOnShortcut = (event: globalThis.KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        input.current?.focus();
        setOpen(true);
      }
    };
    window.addEventListener("keydown", focusOnShortcut);
    return () => window.removeEventListener("keydown", focusOnShortcut);
  }, []);

  return (
    <form
      role="search"
      onSubmit={submit}
      onBlur={(event) => {
        if (!event.currentTarget.contains(event.relatedTarget as Node | null)) {
          setOpen(false);
        }
      }}
      className={cn(
        className,
        "relative flex-row items-center gap-2.5 text-ink-600 focus-within:shadow-[inset_0_-2px_0_var(--color-primary)]",
      )}
    >
      <Search size={16} aria-hidden />
      <input
        ref={input}
        type="search"
        role="combobox"
        aria-label={t("searchLabel")}
        aria-expanded={isOpen}
        aria-controls={listboxId}
        aria-autocomplete="list"
        aria-activedescendant={activeItem ? `${listboxId}-${activeItem.key}` : undefined}
        placeholder={t("searchPlaceholder")}
        value={query}
        onFocus={() => setOpen(true)}
        onChange={(event) => {
          setQuery(event.target.value);
          setOpen(true);
          setActiveIndex(0);
        }}
        onKeyDown={handleKeyDown}
        className="w-full bg-transparent text-sm text-foreground outline-none placeholder:text-ink-600"
      />
      <kbd className="num text-xs">Ctrl K</kbd>
      {isOpen ? (
        <div
          id={listboxId}
          role="listbox"
          aria-label={t("searchLabel")}
          className="absolute inset-x-0 top-full z-50 mt-1 overflow-hidden rounded-md border bg-card py-1 shadow-lg"
        >
          {results.length > 0 ? (
            results.map((item, index) => {
              const Icon = item.icon;
              const active = index === activeIndex;
              return (
                <button
                  key={item.key}
                  id={`${listboxId}-${item.key}`}
                  type="button"
                  role="option"
                  aria-selected={active}
                  onMouseDown={(event) => event.preventDefault()}
                  onMouseEnter={() => setActiveIndex(index)}
                  onClick={() => go(item.href)}
                  className={cn(
                    "flex w-full items-center gap-2.5 px-3 py-2 text-start text-sm text-foreground outline-none",
                    active && "bg-accent text-accent-foreground",
                  )}
                >
                  <Icon size={16} strokeWidth={1.6} aria-hidden />
                  <span>{tNav(item.key)}</span>
                </button>
              );
            })
          ) : (
            <p role="status" className="px-3 py-2 text-sm text-ink-600">
              {t("searchNoResults")}
            </p>
          )}
        </div>
      ) : null}
    </form>
  );
}
