import type { ReactNode } from "react";
import dynamic from "next/dynamic";
import { Link } from "@/i18n/navigation";
import { Reveal } from "@/components/motion/reveal";
import { Card, Overline } from "@/components/ui/card";
const Sparkline = dynamic(() => import("./sparkline").then((m) => m.Sparkline), {
  ssr: false,
});

type KpiTileProps = {
  label: string;
  value: ReactNode;
  note: ReactNode;
  trend: number[];
  order: number;
  href?: string;
};

export function KpiTile({ label, value, note, trend, order, href }: KpiTileProps) {
  const body = (
    <Card className="flex h-full flex-col gap-3 p-5 transition-colors hover:border-primary/40">
      <Overline className="mb-0">{label}</Overline>
      <div className="text-h1 font-semibold [&_.num]:font-sans [&_.num]:tabular-nums">
        {value}
      </div>
      {trend.length > 0 ? <Sparkline values={trend} /> : null}
      <div className="mt-auto">{note}</div>
    </Card>
  );
  return (
    <Reveal delay={order * 0.05} className="h-full">
      {href ? <Link href={href} className="block h-full">{body}</Link> : body}
    </Reveal>
  );
}
