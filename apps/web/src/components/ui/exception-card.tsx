import * as React from "react";
import { Link } from "@/i18n/navigation";
import { AlertTriangle } from "lucide-react";
import { Card } from "./card";
import { cn } from "@/lib/utils";

export type ExceptionSeverity = "low" | "medium" | "high" | "critical";

const SEVERITY_STYLES: Record<ExceptionSeverity, string> = {
  low: "border-s-4 border-info-700 bg-info-100 text-info-900",
  medium: "border-s-4 border-warn-700 bg-warn-100 text-warn-900",
  high: "border-s-4 border-danger-700 bg-danger-100 text-danger-900",
  critical: "border-s-4 border-danger-700 bg-danger-100 text-danger-900",
};

export interface ExceptionCardProps {
  severity: ExceptionSeverity;
  title: string;
  why?: string;
  source?: string;
  owner?: string;
  dueDate?: string;
  nextAction?: string;
  href?: string;
  className?: string;
}

export function ExceptionCard({
  severity,
  title,
  why,
  source,
  owner,
  dueDate,
  nextAction,
  href,
  className,
}: ExceptionCardProps) {
  const body = (
    <Card className={cn("p-4", SEVERITY_STYLES[severity], className)}>
      <div className="flex items-start gap-2.5">
        <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden />
        <div className="min-w-0 flex-1">
          <div className="text-ui font-semibold">{title}</div>
          {why ? <p className="mt-1 text-caption">{why}</p> : null}
          <dl className="mt-2 grid grid-cols-2 gap-x-3 gap-y-1 text-caption">
            {source ? (
              <>
                <dt className="font-medium">Source</dt>
                <dd className="num">{source}</dd>
              </>
            ) : null}
            {owner ? (
              <>
                <dt className="font-medium">Owner</dt>
                <dd>{owner}</dd>
              </>
            ) : null}
            {dueDate ? (
              <>
                <dt className="font-medium">Due</dt>
                <dd className="num">{dueDate}</dd>
              </>
            ) : null}
          </dl>
          {nextAction ? (
            <div className="mt-2 text-caption font-medium">{nextAction}</div>
          ) : null}
        </div>
      </div>
    </Card>
  );
  if (!href) return body;
  return (
    <Link href={href} className="block">
      {body}
    </Link>
  );
}
