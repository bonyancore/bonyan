import { Chip, type ChipProps } from "./chip";

export type StatusChipProps = Omit<ChipProps, "marker">;

export function StatusChip({ tone = "neutral", ...props }: StatusChipProps) {
  return <Chip tone={tone} marker {...props} />;
}
