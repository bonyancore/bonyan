import { Progress } from "@/components/ui/kanban-card";

type Item = {
  name: string;
  /** Percent (0–100). Null means the source has no value yet. */
  actual: number | null;
  planned: number | null;
  cpi?: number | null;
  spi?: number | null;
};

const clampPercent = (value: number) => Math.max(0, Math.min(100, value));

export function PackageProgress({
  items,
  plannedLabel,
  unavailableLabel,
}: {
  items: Item[];
  plannedLabel: string;
  unavailableLabel: string;
}) {
  return (
    <ul className="flex flex-col gap-4">
      {items.map((item) => (
        <li key={item.name} className="flex flex-col gap-1.5">
          <div className="flex items-baseline justify-between gap-3 text-ui">
            <span className="font-semibold">{item.name}</span>
            <span className="num font-semibold">
              {item.actual === null ? "—" : `${Math.round(item.actual)}%`}
            </span>
          </div>
          {item.actual === null ? (
            <p className="text-caption text-muted-foreground">{unavailableLabel}</p>
          ) : (
            <div className="relative">
              <Progress value={clampPercent(item.actual)} />
              {item.planned !== null ? (
                <i
                  role="img"
                  aria-label={`${plannedLabel} ${Math.round(item.planned)}%`}
                  className="absolute -inset-y-1 w-0.5 rounded-full bg-ink-950"
                  style={{ insetInlineStart: `${clampPercent(item.planned)}%` }}
                />
              ) : null}
            </div>
          )}
          {item.cpi != null || item.spi != null ? (
            <div className="flex flex-wrap gap-2 text-caption text-muted-foreground">
              {item.cpi != null ? <span className="num">CPI {item.cpi.toFixed(2)}</span> : null}
              {item.spi != null ? <span className="num">SPI {item.spi.toFixed(2)}</span> : null}
            </div>
          ) : null}
        </li>
      ))}
    </ul>
  );
}
