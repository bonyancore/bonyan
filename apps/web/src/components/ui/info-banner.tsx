import * as React from "react";
import { AlertTriangle, CheckCircle2, Info, XCircle } from "lucide-react";
import { cn } from "@/lib/utils";

export interface InfoBannerProps extends React.HTMLAttributes<HTMLDivElement> {
  tone?: "warn" | "info" | "danger" | "ok";
  title?: string;
  action?: React.ReactNode;
}

const TONE_STYLES: Record<NonNullable<InfoBannerProps["tone"]>, string> = {
  warn: "bg-warn-100 text-warn-900 border-s-4 border-warn-700",
  info: "bg-info-100 text-info-900 border-s-4 border-info-700",
  danger: "bg-danger-100 text-danger-900 border-s-4 border-danger-700",
  ok: "bg-ok-100 text-ok-800 border-s-4 border-ok-600",
};

const TONE_ICONS: Record<NonNullable<InfoBannerProps["tone"]>, React.ComponentType<{ className?: string }>> = {
  warn: AlertTriangle,
  info: Info,
  danger: XCircle,
  ok: CheckCircle2,
};

export function InfoBanner({
  tone = "warn",
  title,
  action,
  children,
  className,
  ...props
}: InfoBannerProps) {
  const Icon = TONE_ICONS[tone];
  return (
    <div
      role={tone === "danger" ? "alert" : "status"}
      className={cn(
        "flex flex-wrap items-center justify-between gap-3 rounded-lg px-5 py-3.5 text-ui",
        TONE_STYLES[tone],
        className,
      )}
      {...props}
    >
      <div className="flex items-start gap-2.5">
        <Icon className="mt-0.5 size-4 shrink-0" aria-hidden />
        <div>
          {title ? <div className="font-semibold">{title}</div> : null}
          <div>{children}</div>
        </div>
      </div>
      {action ? <div className="ms-auto shrink-0">{action}</div> : null}
    </div>
  );
}
