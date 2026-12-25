"use client";

import * as React from "react";
import { useTranslations } from "next-intl";
import { StatusChip } from "@/components/ui/status-chip";
import type { RouteStatus } from "@/config/navigation";

export const SHOW_BUILD_STATUS =
  process.env.NEXT_PUBLIC_SHOW_BUILD_STATUS !== "false";

export interface FeatureStatusProps {
  status: RouteStatus;
  missing?: readonly string[];
  className?: string;
}

export function FeatureStatus({
  status,
  missing,
  className,
}: FeatureStatusProps) {
  const t = useTranslations("buildStatus");
  const [open, setOpen] = React.useState(false);

  if (!SHOW_BUILD_STATUS || status === "ready") {
    return null;
  }

  if (status === "development") {
    return (
      <StatusChip tone="neutral" className={className}>
        {t("development")}
      </StatusChip>
    );
  }

  const hasMissing = Boolean(missing && missing.length > 0);

  return (
    <span className="relative inline-flex items-center">
      {hasMissing ? (
        <button
          type="button"
          onClick={() => setOpen((prev) => !prev)}
          onBlur={() => setOpen(false)}
          aria-expanded={open}
          className="inline-flex items-center focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring"
        >
          <StatusChip tone="warn" className={className}>
            {t("partial")}
          </StatusChip>
        </button>
      ) : (
        <StatusChip tone="warn" className={className}>
          {t("partial")}
        </StatusChip>
      )}
      {open && hasMissing ? (
        <div
          role="dialog"
          aria-label={t("missingTitle")}
          className="absolute start-0 top-full z-30 mt-2 w-64 rounded-md bg-popover p-3 text-popover-foreground shadow-md"
        >
          <p className="mb-1.5 text-micro font-semibold text-ink-700">
            {t("missingTitle")}
          </p>
          <ul className="space-y-1 text-caption text-ink-700">
            {missing!.map((item) => (
              <li key={item}>• {item}</li>
            ))}
          </ul>
        </div>
      ) : null}
    </span>
  );
}
