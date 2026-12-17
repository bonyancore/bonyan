import { Progress } from "@/components/ui/kanban-card";

type Item = {
  name: string;
  actual: number;
  planned: number;
  cpi?: number | null;
  spi?: number | null;
  status?: string;
};

export function PackageProgress({ items, plannedLabel }: { items: Item[]; plannedLabel: string }) {
  return (
    <ul className="flex flex-col gap-4">
      {items.map((item) => (
        <li key={item.name} className="flex flex-col gap-1.5">
          <div className="flex items-baseline justify-between gap-3 text-ui">
            <span className="font-semibold">{item.name}</span>
            <span className="num font-semibold">{Math.round(item.actual)}%</span>
          </div>
          <div className="relative">
            <Progress value={item.actual} />
            <i
              role="img"
              aria-label={`${plannedLabel} ${Math.round(item.planned)}%`}
              className="absolute -inset-y-1 w-0.5 rounded-full bg-ink-950"
              style={{ insetInlineStart: `${item.planned}%` }}
            />
          </div>
          {item.cpi != null || item.spi != null || item.status ? (
            <div className="flex flex-wrap gap-2 text-caption text-muted-foreground">
              {item.cpi != null ? <span>CPI {item.cpi.toFixed(2)}</span> : null}
              {item.spi != null ? <span>SPI {item.spi.toFixed(2)}</span> : null}
              {item.status ? <span>{item.status}</span> : null}
            </div>
          ) : null}
        </li>
      ))}
    </ul>
  );
}
