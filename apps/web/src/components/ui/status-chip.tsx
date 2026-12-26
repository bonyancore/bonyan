import { toneForState, type SemanticState } from "@/lib/status";
import { Chip, type ChipProps } from "./chip";

export type StatusChipProps = Omit<ChipProps, "marker"> & {
  /** Semantic state; `tone` still wins when both are given. */
  state?: SemanticState;
};

export function StatusChip({ tone, state, ...props }: StatusChipProps) {
  const resolved = tone ?? (state ? toneForState(state) : "neutral");
  return <Chip tone={resolved} marker data-state={state} {...props} />;
}
