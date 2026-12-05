"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { Link, usePathname } from "@/i18n/navigation";
import type { Locale } from "@/i18n/locales";
import type { MarketingContent, NavId } from "@/content/marketing/types";
import { BrandMark } from "./BrandMark";
import { useMarketing } from "./scene/MarketingContext";

export function scrollToMarketingSection(id: string) {
  const reduced = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  if (id === "top") {
    window.scrollTo({ top: 0, behavior: reduced ? "auto" : "smooth" });
    return;
  }
  const el = document.getElementById(id);
  if (!el) return;
  const extra = id === "system" ? el.offsetHeight * 0.18 : 0;
  const offset = id === "system" || id === "loop" ? 0 : 76;
  window.scrollTo({
    top: el.getBoundingClientRect().top + window.scrollY - offset + extra,
    behavior: reduced ? "auto" : "smooth",
  });
}

export function MarketingHeader({
  locale,
  content,
}: {
  locale: Locale;
  content: MarketingContent;
}) {
  const pathname = usePathname();
  const otherLocale: Locale = locale === "ar" ? "en" : "ar";
  const { openDialog } = useMarketing();

  const [menuOpen, setMenuOpen] = useState(false);
  const [activeId, setActiveId] = useState<NavId | null>(null);
  const [raised, setRaised] = useState(false);
  const [progress, setProgress] = useState(0);

  const barRef = useRef<HTMLDivElement | null>(null);
  const navRef = useRef<HTMLElement | null>(null);
  const pillRef = useRef<HTMLElement | null>(null);
  const burgerRef = useRef<HTMLButtonElement | null>(null);
  const menuRef = useRef<HTMLDivElement | null>(null);

  const updatePill = useCallback((id: NavId | null) => {
    const pill = pillRef.current;
    const nav = navRef.current;
    if (!pill || !nav) return;
    if (!id) {
      pill.style.opacity = "0";
      return;
    }
    const activeBtn = nav.querySelector<HTMLButtonElement>(`button[data-go="${id}"]`);
    if (!activeBtn) {
      pill.style.opacity = "0";
      return;
    }
    pill.style.opacity = "1";
    pill.style.width = `${activeBtn.offsetWidth}px`;
    pill.style.transform = `translateX(${activeBtn.offsetLeft}px)`;
  }, []);

  useEffect(() => {
    const onScroll = () => {
      const max = document.documentElement.scrollHeight - window.innerHeight;
      setProgress(max > 0 ? window.scrollY / max : 0);
      setRaised(window.scrollY > 8);

      let nextActive: NavId | null = null;
      for (const item of content.nav.items) {
        const el = document.getElementById(item.id);
        if (el && el.getBoundingClientRect().top < window.innerHeight * 0.45) {
          nextActive = item.id;
        }
      }
      const nextEl = document.getElementById("next");
      if (nextEl && nextEl.getBoundingClientRect().top < window.innerHeight * 0.45) {
        nextActive = null;
      }
      setActiveId(nextActive);
      updatePill(nextActive);
    };

    onScroll();
    window.addEventListener("scroll", onScroll, { passive: true });
    window.addEventListener("resize", onScroll);
    return () => {
      window.removeEventListener("scroll", onScroll);
      window.removeEventListener("resize", onScroll);
    };
  }, [content.nav.items, updatePill]);

  useEffect(() => {
    updatePill(activeId);
  }, [activeId, updatePill]);

  useEffect(() => {
    const menuEl = menuRef.current;
    if (menuEl) {
      menuEl.inert = !menuOpen;
    }
  }, [menuOpen]);

  useEffect(() => {
    if (!menuOpen) return;
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        setMenuOpen(false);
        burgerRef.current?.focus();
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [menuOpen]);

  const handleGo = (id: string) => {
    setMenuOpen(false);
    scrollToMarketingSection(id);
  };

  return (
    <header className={`top${menuOpen ? " open" : ""}`}>
      <div
        ref={barRef}
        className={`bar${raised ? " raised" : ""}`}
        style={{ "--p": progress } as React.CSSProperties}
      >
        <a
          className="brand"
          href="#top"
          onClick={(e) => {
            e.preventDefault();
            handleGo("top");
          }}
        >
          <span className="logo">
            <BrandMark />
          </span>
          {content.meta.brand}
        </a>

        <nav ref={navRef} aria-label={content.nav.ariaLabel}>
          <i ref={pillRef} className="pill" aria-hidden="true" />
          {content.nav.items.map((item) => (
            <button
              key={item.id}
              type="button"
              data-go={item.id}
              className={activeId === item.id ? "on" : undefined}
              onClick={() => handleGo(item.id)}
            >
              {item.label}
            </button>
          ))}
        </nav>

        <div className="top-actions">
          <Link href={pathname} locale={otherLocale} className="lang" lang={otherLocale}>
            {content.nav.switchLanguageLabel}
          </Link>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => {
              setMenuOpen(false);
              openDialog("demo");
            }}
          >
            {content.nav.requestDemo}
          </button>
          <button
            ref={burgerRef}
            type="button"
            className="burger"
            aria-expanded={menuOpen}
            aria-controls="mk-menu"
            aria-label={content.nav.menuLabel}
            onClick={() => setMenuOpen((prev) => !prev)}
          >
            <i />
            <i />
          </button>
        </div>

        <i className="progress" aria-hidden="true" />
      </div>

      <div ref={menuRef} className="menu" id="mk-menu">
        {content.nav.items.map((item, i) => (
          <button
            key={item.id}
            type="button"
            style={{ "--i": i } as React.CSSProperties}
            onClick={() => handleGo(item.id)}
          >
            {item.label}
          </button>
        ))}
        <button
          type="button"
          className="btn btn-primary"
          onClick={() => {
            setMenuOpen(false);
            openDialog("demo");
          }}
        >
          {content.nav.requestDemo}
        </button>
      </div>
    </header>
  );
}
