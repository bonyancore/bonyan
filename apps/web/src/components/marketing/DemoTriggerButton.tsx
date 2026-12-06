"use client";

import { useMarketing, type DemoDialogKind } from "./scene/MarketingContext";

export function DemoTriggerButton({
  kind,
  className,
  label,
}: {
  kind: DemoDialogKind;
  className: string;
  label: string;
}) {
  const { openDialog } = useMarketing();
  return (
    <button type="button" className={className} onClick={() => openDialog(kind)}>
      {label}
    </button>
  );
}
