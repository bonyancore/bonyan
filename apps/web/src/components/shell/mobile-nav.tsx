"use client";

import { useTranslations } from "next-intl";
import { isActive, type NavItemConfig } from "@/config/navigation";
import { Link, usePathname } from "@/i18n/navigation";
import { cn } from "@/lib/utils";
import { useVisibleNavItems } from "./use-visible-nav";

/** The five destinations that stay reachable from a phone on site. */
const MOBILE_KEYS: readonly NavItemConfig["key"][] = [
  "home",
  "tasks",
  "site",
  "projects",
  "system",
];

export function MobileNav() {
  const t = useTranslations("nav");
  const pathname = usePathname();
  const visibleItems = useVisibleNavItems().filter((item) => MOBILE_KEYS.includes(item.key));

  return (
    <nav
      aria-label={t("label")}
      className="fixed inset-x-0 bottom-0 z-40 flex items-stretch border-t bg-card pb-[env(safe-area-inset-bottom)] md:hidden"
    >
      {visibleItems.map(({ key, href, icon: Icon }) => {
        const active = isActive(pathname, href);

        return (
          <Link
            key={key}
            href={href}
            aria-current={active ? "page" : undefined}
            className={cn(
              "flex min-w-0 flex-1 flex-col items-center justify-center gap-1 px-1 py-2 text-[11px] leading-3.5 font-medium text-muted-foreground transition-colors active:bg-hover",
              active && "text-primary",
            )}
          >
            <Icon size={20} strokeWidth={1.6} />
            <span className="max-w-full truncate">{t(key)}</span>
          </Link>
        );
      })}
    </nav>
  );
}
