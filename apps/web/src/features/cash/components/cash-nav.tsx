"use client";

import { useTranslations } from "next-intl";
import { Link, usePathname } from "@/i18n/navigation";
import { MoneyNav } from "@/components/shell/money-nav";
import { cn } from "@/lib/utils";

export function CashNav() {
  const t = useTranslations("cashNav");
  const pathname = usePathname();

  const items = [
    { href: "/cash/forecast", label: t("tabForecast") },
    { href: "/cash/receivables", label: t("tabReceivables") },
    { href: "/cash/payables", label: t("tabPayables") },
    { href: "/cash/bank", label: t("tabBank") },
  ];

  return (
    <div className="flex flex-col gap-3">
      <MoneyNav />
      <nav aria-label={t("tabsLabel")} className="flex flex-wrap items-center gap-1.5">
        {items.map((item) => {
          const active = pathname === item.href || pathname.startsWith(`${item.href}/`);
          return (
            <Link
              key={item.href}
              href={item.href}
              aria-current={active ? "page" : undefined}
              className={cn(
                "rounded-[4px] border px-2.5 py-1 text-caption font-medium transition-colors",
                active
                  ? "border-ink-900 bg-ink-900 text-white"
                  : "border-border bg-card text-muted-foreground hover:bg-hover hover:text-foreground",
              )}
            >
              {item.label}
            </Link>
          );
        })}
      </nav>
    </div>
  );
}
