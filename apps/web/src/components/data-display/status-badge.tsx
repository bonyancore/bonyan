import { cva, type VariantProps } from "class-variance-authority";
import { AlertTriangle, CheckCircle2, CircleDot, Clock, XCircle } from "lucide-react";
import { toneForState, type SemanticState } from "@/lib/status";
import { cn } from "@/lib/utils";

const badgeVariants = cva(
  "inline-flex h-6 items-center gap-1.5 whitespace-nowrap rounded-sm px-[9px] text-[12.5px] font-semibold",
  {
    variants: {
      tone: {
        neutral: "bg-sand-200 text-ink-700",
        primary: "bg-steel-100 text-steel-900",
        ok: "bg-ok-100 text-ok-800",
        warn: "bg-warn-100 text-warn-900",
        danger: "bg-danger-100 text-danger-900",
        info: "bg-info-100 text-info-900",
        ai: "bg-purple-100 text-purple-800",
      },
    },
    defaultVariants: { tone: "neutral" },
  },
);

export type StatusBadgeTone = NonNullable<VariantProps<typeof badgeVariants>["tone"]>;

const TONE_ICONS = {
  neutral: CircleDot,
  primary: CircleDot,
  ok: CheckCircle2,
  warn: AlertTriangle,
  danger: XCircle,
  info: Clock,
  ai: Clock,
} as const;

export interface StatusBadgeProps {
  label: string;
  tone?: StatusBadgeTone;
  /** Canonical semantic state; when set it overrides `tone`. */
  state?: SemanticState;
  className?: string;
}

/** Status with an icon and text label, so meaning never depends on colour alone. */
export function StatusBadge({ label, tone, state, className }: StatusBadgeProps) {
  const resolvedTone: StatusBadgeTone = state ? toneForState(state) : (tone ?? "neutral");
  const Icon = TONE_ICONS[resolvedTone];
  return (
    <span className={cn(badgeVariants({ tone: resolvedTone }), className)} data-state={state}>
      <Icon aria-hidden className="size-3.5 shrink-0" />
      {label}
    </span>
  );
}
