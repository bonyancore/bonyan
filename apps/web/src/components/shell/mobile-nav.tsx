"use client";

import * as React from "react";
import { Menu } from "lucide-react";
import { useTranslations } from "next-intl";
import { Drawer } from "@/components/ui/drawer";
import { isActive, type NavItemConfig } from "@/config/navigation";
import { Link, usePathname } from "@/i18n/navigation";
import { cn } from "@/lib/utils";
import { useVisibleNavItems } from "./use-visible-nav";

const MOBILE_KEYS: readonly NavItemConfig["key"][] = [
  "home",
  "tasks",
  "site",
  "procurement",
];

export function MobileNav() {
  const t = useTranslations("nav");
  const tCommon = useTranslations("common");
  const pathname = usePathname();
  const allItems = useVisibleNavItems();
  const primaryItems = allItems.filter((item) => MOBILE_KEYS.includes(item.key));
  const [moreOpen, setMoreOpen] = React.useState(false);

  return (
    <>
      <nav
        aria-label={t("label")}
        className="fixed inset-x-0 bottom-0 z-40 flex items-stretch border-t bg-card pb-[env(safe-area-inset-bottom)] md:hidden"
      >
        {primaryItems.map(({ key, href, icon: Icon }) => {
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
        <button
          type="button"
          onClick={() => setMoreOpen(true)}
          aria-expanded={moreOpen}
          className="flex min-w-0 flex-1 flex-col items-center justify-center gap-1 px-1 py-2 text-[11px] leading-3.5 font-medium text-muted-foreground transition-colors active:bg-hover"
        >
          <Menu size={20} strokeWidth={1.6} aria-hidden />
          <span className="max-w-full truncate">{t("more")}</span>
        </button>
      </nav>

      <Drawer
        open={moreOpen}
        onOpenChange={setMoreOpen}
        title={t("label")}
        closeLabel={tCommon("cancel")}
        size="md"
      >
        <ul className="flex flex-col gap-1">
          {allItems.map(({ key, href, icon: Icon }) => {
            const active = isActive(pathname, href);
            return (
              <li key={key}>
                <Link
                  href={href}
                  onClick={() => setMoreOpen(false)}
                  aria-current={active ? "page" : undefined}
                  className={cn(
                    "flex items-center gap-3 rounded-md px-3 py-2.5 text-ui font-medium text-ink-700 transition-colors hover:bg-hover hover:text-foreground",
                    active && "bg-accent font-semibold text-accent-foreground",
                  )}
                >
                  <Icon size={18} strokeWidth={1.6} aria-hidden />
                  <span>{t(key)}</span>
                </Link>
              </li>
            );
          })}
        </ul>
      </Drawer>
    </>
  );
}
