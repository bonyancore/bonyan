import * as React from "react";
import { Link } from "@/i18n/navigation";
import { cn } from "@/lib/utils";

export interface RelationItem {
  label: string;
  type: "source" | "downstream" | "related";
  href?: string;
  value: string;
}

export interface RecordRelationsProps {
  items: RelationItem[];
  emptyLabel?: string;
  className?: string;
}

const TYPE_LABEL: Record<RelationItem["type"], string> = {
  source: "Source",
  downstream: "Downstream",
  related: "Related",
};

export function RecordRelations({
  items,
  emptyLabel = "No related records.",
  className,
}: RecordRelationsProps) {
  if (items.length === 0) {
    return <p className={cn("text-caption text-muted-foreground", className)}>{emptyLabel}</p>;
  }
  return (
    <ul className={cn("space-y-1.5", className)}>
      {items.map((r, i) => (
        <li
          key={i}
          className="flex items-center justify-between gap-2 rounded-md bg-sand-100 px-3 py-2 text-caption"
        >
          <span className="text-muted-foreground">{TYPE_LABEL[r.type]} · {r.label}</span>
          {r.href ? (
            <Link href={r.href} className="num text-primary hover:underline">
              {r.value}
            </Link>
          ) : (
            <span className="num text-foreground">{r.value}</span>
          )}
        </li>
      ))}
    </ul>
  );
}
