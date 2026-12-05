import type { ReactNode } from "react";
import type { BuildStatus } from "@/content/marketing/types";

export function BrandMark() {
  return (
    <svg viewBox="0 0 24 24" aria-hidden="true">
      <path d="M4 3h16v4h-6v10h6v4H4v-4h6V7H4z" />
    </svg>
  );
}

export function StatusChip({ status, label }: { status: BuildStatus; label: string }) {
  return <span className={`chip chip-${status}`}>{label}</span>;
}

export function Num({ children }: { children: ReactNode }) {
  return <bdi className="num">{children}</bdi>;
}

const RICH_RE = /(?:EGP )?(?:[A-Z]{2,4}-\d+|\d{1,3}(?:,\d{3})+|\d\d-\d{3})/g;

export function RichText({ text }: { text: string }) {
  const parts: ReactNode[] = [];
  let lastIndex = 0;
  for (const match of text.matchAll(RICH_RE)) {
    const idx = match.index ?? 0;
    if (idx > lastIndex) {
      parts.push(text.slice(lastIndex, idx));
    }
    parts.push(
      <bdi key={`${idx}-${match[0]}`} className="num">
        {match[0]}
      </bdi>,
    );
    lastIndex = idx + match[0].length;
  }
  if (lastIndex < text.length) {
    parts.push(text.slice(lastIndex));
  }
  return <>{parts}</>;
}
