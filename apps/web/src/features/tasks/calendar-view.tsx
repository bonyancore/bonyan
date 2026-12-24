"use client";

import * as React from "react";
import { useLocale, useTranslations } from "next-intl";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import type { TaskSummaryDto } from "./api";
import type { CardData } from "./types";

type CalendarViewProps = {
  items: readonly TaskSummaryDto[];
  cards: Record<string, CardData>;
  onOpen: (id: string) => void;
};

export function CalendarView({ items, cards, onOpen }: CalendarViewProps) {
  const t = useTranslations("tasks");
  const locale = useLocale();

  const grouped = React.useMemo(() => {
    const map = new Map<string, CardData[]>();
    const undated: CardData[] = [];

    for (const task of items) {
      const card = cards[task.id];
      if (!card) continue;
      if (!task.dueDate) {
        undated.push(card);
        continue;
      }
      const key = task.dueDate.slice(0, 10);
      const list = map.get(key) ?? [];
      list.push(card);
      map.set(key, list);
    }

    const sortedDates = [...map.entries()].sort(([a], [b]) => a.localeCompare(b));
    return { sortedDates, undated };
  }, [items, cards]);

  const fmt = new Intl.DateTimeFormat(locale, {
    weekday: "short",
    month: "short",
    day: "numeric",
  });

  return (
    <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
      {grouped.sortedDates.map(([dateKey, list]) => (
        <Card key={dateKey} className="flex flex-col gap-2.5 p-4">
          <div className="flex items-center justify-between border-b-2 border-ink-900 pb-2">
            <h2 className="text-ui font-semibold text-foreground">
              {fmt.format(new Date(`${dateKey}T00:00:00`))}
            </h2>
            <span className="num text-xs text-ink-600">{list.length}</span>
          </div>
          <ul className="space-y-2">
            {list.map((card) => (
              <li key={card.id}>
                <button
                  type="button"
                  onClick={() => onOpen(card.id)}
                  className="flex w-full flex-col gap-1 rounded-md border border-border p-2.5 text-start transition-colors hover:bg-hover"
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="num text-xs font-semibold text-ink-700">{card.code}</span>
                    <Chip tone={card.tag.tone}>{card.tag.label}</Chip>
                  </div>
                  <p className="truncate text-ui font-medium text-foreground">{card.title}</p>
                </button>
              </li>
            ))}
          </ul>
        </Card>
      ))}
      {grouped.undated.length > 0 ? (
        <Card className="flex flex-col gap-2.5 p-4">
          <div className="flex items-center justify-between border-b-2 border-ink-900 pb-2">
            <h2 className="text-ui font-semibold text-foreground">{t("noDue")}</h2>
            <span className="num text-xs text-ink-600">{grouped.undated.length}</span>
          </div>
          <ul className="space-y-2">
            {grouped.undated.map((card) => (
              <li key={card.id}>
                <button
                  type="button"
                  onClick={() => onOpen(card.id)}
                  className="flex w-full flex-col gap-1 rounded-md border border-border p-2.5 text-start transition-colors hover:bg-hover"
                >
                  <div className="flex items-center justify-between gap-2">
                    <span className="num text-xs font-semibold text-ink-700">{card.code}</span>
                    <Chip tone={card.tag.tone}>{card.tag.label}</Chip>
                  </div>
                  <p className="truncate text-ui font-medium text-foreground">{card.title}</p>
                </button>
              </li>
            ))}
          </ul>
        </Card>
      ) : null}
    </div>
  );
}
