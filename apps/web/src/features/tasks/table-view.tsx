"use client";

import { useTranslations } from "next-intl";
import { Card } from "@/components/ui/card";
import { Chip } from "@/components/ui/chip";
import { columnIds, columnTones, type BoardState, type CardData, type ColumnId } from "./types";

type TableViewProps = {
  board: BoardState;
  cards: Record<string, CardData>;
  onOpen: (id: string) => void;
};

export function TableView({ board, cards, onOpen }: TableViewProps) {
  const t = useTranslations("tasks");

  const rows: Array<{ id: string; column: ColumnId; card: CardData }> = [];
  for (const column of columnIds) {
    for (const id of board[column]) {
      const card = cards[id];
      if (card) rows.push({ id, column, card });
    }
  }

  return (
    <Card className="overflow-x-auto">
      <table className="w-full border-collapse text-start text-sm">
        <thead>
          <tr className="border-b-2 border-ink-900 text-overline text-ink-600">
            <th className="px-4 py-3 text-start font-medium">{t("table.code")}</th>
            <th className="px-4 py-3 text-start font-medium">{t("table.title")}</th>
            <th className="px-4 py-3 text-start font-medium">{t("table.status")}</th>
            <th className="px-4 py-3 text-start font-medium">{t("table.kind")}</th>
            <th className="px-4 py-3 text-start font-medium">{t("table.assignee")}</th>
            <th className="px-4 py-3 text-start font-medium">{t("table.due")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map(({ id, column, card }) => (
            <tr
              key={id}
              onClick={() => onOpen(id)}
              className="cursor-pointer border-b last:border-b-0 hover:bg-hover"
            >
              <td className="px-4 py-3 text-xs font-semibold text-ink-700"><span className="num">{card.code}</span></td>
              <td className="px-4 py-3 font-medium text-foreground">{card.title}</td>
              <td className="px-4 py-3">
                <Chip tone={columnTones[column]}>{t(`columns.${column}`)}</Chip>
              </td>
              <td className="px-4 py-3">
                <Chip tone={card.tag.tone}>{card.tag.label}</Chip>
              </td>
              <td className="px-4 py-3 text-caption text-ink-700">{card.assignee.name}</td>
              <td className="px-4 py-3">
                <Chip tone={card.due.tone} marker={false}>
                  {card.due.label}
                </Chip>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </Card>
  );
}
