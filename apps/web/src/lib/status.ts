/**
 * Canonical semantic status vocabulary (plan UX-003).
 *
 * Feature/domain modules map their API status strings to one of these semantic
 * states. Styling lives in the UI primitives so no screen maps an API string
 * directly to a colour.
 */
export type SemanticState =
  | "neutral"
  | "current"
  | "inProgress"
  | "waiting"
  | "attention"
  | "blocked"
  | "completed"
  | "rejected"
  | "cancelled";

export type StatusTone = "neutral" | "primary" | "ok" | "warn" | "danger" | "info" | "ai";

export interface SemanticStateSpec {
  tone: StatusTone;
  /** Short English fallback label. Screens should pass a localized label. */
  label: string;
}

export const SEMANTIC_STATES: Record<SemanticState, SemanticStateSpec> = {
  neutral: { tone: "neutral", label: "Not started" },
  current: { tone: "primary", label: "Current" },
  inProgress: { tone: "info", label: "In progress" },
  waiting: { tone: "ai", label: "Waiting" },
  attention: { tone: "warn", label: "Needs attention" },
  blocked: { tone: "danger", label: "Blocked" },
  completed: { tone: "ok", label: "Completed" },
  rejected: { tone: "danger", label: "Rejected" },
  cancelled: { tone: "neutral", label: "Cancelled" },
};

export function toneForState(state: SemanticState): StatusTone {
  return SEMANTIC_STATES[state].tone;
}

/** Tailwind classes for the timeline node + connector rail, keyed by semantic state. */
export const STATE_NODE_CLASS: Record<SemanticState, string> = {
  neutral: "border-sand-500 bg-sand-200 text-ink-700",
  current: "border-primary bg-primary text-primary-foreground",
  inProgress: "border-info-700 bg-info-100 text-info-900",
  waiting: "border-purple-600 bg-purple-100 text-purple-800",
  attention: "border-warn-700 bg-warn-100 text-warn-900",
  blocked: "border-danger-700 bg-danger-100 text-danger-900",
  completed: "border-ok-600 bg-ok-100 text-ok-800",
  rejected: "border-danger-700 bg-danger-100 text-danger-900",
  cancelled: "border-sand-500 bg-muted text-muted-foreground",
};

export const STATE_CONNECTOR_CLASS: Record<SemanticState, string> = {
  neutral: "bg-sand-400",
  current: "bg-primary",
  inProgress: "bg-info-700",
  waiting: "bg-purple-600",
  attention: "bg-warn-700",
  blocked: "bg-danger-700",
  completed: "bg-ok-600",
  rejected: "bg-danger-700",
  cancelled: "bg-sand-400",
};
