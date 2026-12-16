import type { ChipProps } from "@/components/ui/chip";

export type StatusTone = NonNullable<ChipProps["tone"]>;

/** Colour tone for a project lifecycle status. Unknown values stay neutral. */
export function projectStatusTone(status: string): StatusTone {
  switch (status) {
    case "ACTIVE":
      return "ok";
    case "SETUP":
    case "DRAFT":
      return "info";
    case "ON_HOLD":
      return "warn";
    case "CLOSING":
      return "primary";
    case "CANCELLED":
      return "danger";
    default:
      return "neutral";
  }
}
