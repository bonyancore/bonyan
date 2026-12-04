"use client";

import { useSyncExternalStore } from "react";
import { Link, usePathname, useRouter } from "@/i18n/navigation";
import type { Locale } from "@/i18n/locales";
import type { LandingContent } from "@/content/landing.types";

interface MarketingHeaderProps {
  locale: Locale;
  content: LandingContent["nav"];
}

function subscribeTheme(callback: () => void) {
  const obs = new MutationObserver(callback);
  obs.observe(document.documentElement, {
    attributes: true,
    attributeFilter: ["class"],
  });
  const mq = window.matchMedia("(prefers-color-scheme: dark)");
  mq.addEventListener("change", callback);
  return () => {
    obs.disconnect();
    mq.removeEventListener("change", callback);
  };
}

function getIsDarkSnapshot() {
  const root = document.documentElement;
  if (root.classList.contains("dark")) return true;
  if (root.classList.contains("light")) return false;
  return window.matchMedia("(prefers-color-scheme: dark)").matches;
}

export function MarketingHeader({ locale, content }: MarketingHeaderProps) {
  const router = useRouter();
  const pathname = usePathname();
  const isDark = useSyncExternalStore(
    subscribeTheme,
    getIsDarkSnapshot,
    () => false,
  );

  const toggleTheme = () => {
    const root = document.documentElement;
    const nextDark = !isDark;
    root.classList.toggle("dark", nextDark);
    root.classList.toggle("light", !nextDark);
  };

  const nextLocale: Locale = locale === "ar" ? "en" : "ar";

  return (
    <header className="sticky top-0 z-40 border-b border-[var(--cc-rule)] bg-[var(--cc-paper)]/92 backdrop-blur-xs">
      <div className="mx-auto flex max-w-[1320px] flex-wrap items-center justify-between gap-3 px-[clamp(14px,3vw,40px)] py-3">
        <Link
          href="/"
          className="flex items-center gap-2.5 text-xl font-extrabold tracking-tight text-[var(--cc-ink)]"
        >
          <span
            aria-hidden
            className="grid size-8 shrink-0 place-items-center rounded-[5px] bg-[var(--cc-signal)] text-[var(--cc-on-signal)]"
          >
            <svg viewBox="0 0 24 24" fill="currentColor" className="size-5">
              <path d="M4 3h16v4H14v10h6v4H4v-4h6V7H4z" />
            </svg>
          </span>
          <span>{content.brand}</span>
        </Link>

        <nav
          aria-label="Sections"
          className="hidden items-center gap-5 text-sm font-medium text-[var(--cc-ink-2)] lg:flex"
        >
          <a href="#breaks" className="transition-colors hover:text-[var(--cc-ink)]">
            {content.links.leaks}
          </a>
          <a href="#sol" className="transition-colors hover:text-[var(--cc-ink)]">
            {content.links.system}
          </a>
          <a href="#proc" className="transition-colors hover:text-[var(--cc-ink)]">
            {content.links.procurement}
          </a>
          <a href="#sav" className="transition-colors hover:text-[var(--cc-ink)]">
            {content.links.savings}
          </a>
          <a href="#roles" className="transition-colors hover:text-[var(--cc-ink)]">
            {content.links.roles}
          </a>
        </nav>

        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            onClick={() => router.replace(pathname, { locale: nextLocale })}
            aria-label={content.switchLang}
            className="rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] px-3 py-1.5 text-sm font-medium text-[var(--cc-ink)] transition-colors hover:border-[var(--cc-ink)]"
          >
            {content.switchLang}
          </button>

          <button
            type="button"
            onClick={toggleTheme}
            aria-label={content.switchTheme}
            aria-pressed={isDark}
            className="rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] px-3 py-1.5 text-sm font-medium text-[var(--cc-ink)] transition-colors hover:border-[var(--cc-ink)]"
          >
            ◐
          </button>

          <Link
            href="/dashboard"
            className="rounded-[5px] border border-[var(--cc-rule)] bg-[var(--cc-surface)] px-3.5 py-1.5 text-sm font-medium text-[var(--cc-ink)] transition-colors hover:border-[var(--cc-ink)]"
          >
            {content.openDashboard}
          </Link>

          <a
            href="#go"
            className="rounded-[5px] border border-[var(--cc-signal)] bg-[var(--cc-signal)] px-3.5 py-1.5 text-sm font-semibold text-[var(--cc-on-signal)] transition-colors hover:border-[var(--cc-ink)]"
          >
            {content.startProject}
          </a>
        </div>
      </div>
    </header>
  );
}
