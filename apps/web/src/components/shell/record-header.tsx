import * as React from "react";
import { Link } from "@/i18n/navigation";
import { StatusBadge } from "@/components/data-display/status-badge";
import { Button } from "@/components/ui/button";
import type { SemanticState } from "@/lib/status";
import { cn } from "@/lib/utils";

export interface RecordHeaderAction {
  label: string;
  onClick?: () => void;
  href?: string;
  variant?: "primary" | "outline" | "ghost" | "danger";
  disabled?: boolean;
}

export interface RecordHeaderProps {
  reference?: string;
  title: string;
  status?: string;
  statusLabel?: string;
  /** Semantic state for the status badge (preferred over raw status colour). */
  state?: SemanticState;
  project?: string;
  owner?: string;
  dates?: { label: string; value: string }[];
  actions?: RecordHeaderAction[];
  className?: string;
}

export function RecordHeader({
  reference,
  title,
  status,
  statusLabel,
  state,
  project,
  owner,
  dates,
  actions,
  className,
}: RecordHeaderProps) {
  return (
    <div className={cn("rounded-lg bg-card px-4 py-4 shadow-hair", className)}>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          {reference ? (
            <div className="num text-caption font-medium text-muted-foreground">{reference}</div>
          ) : null}
          <h1 className="text-h1 text-foreground">{title}</h1>
          <div className="mt-2 flex flex-wrap items-center gap-3 text-caption text-muted-foreground">
            {status ? (
              <StatusBadge state={state} label={statusLabel ?? status} />
            ) : null}
            {project ? <span>Project: {project}</span> : null}
            {owner ? <span>Owner: {owner}</span> : null}
            {dates?.map((d) => (
              <span key={d.label}>
                {d.label}: <span className="num">{d.value}</span>
              </span>
            ))}
          </div>
        </div>
        {actions && actions.length > 0 ? (
          <div className="flex flex-wrap items-center gap-2">
            {actions.map((a) => {
              const btn = (
                <Button
                  variant={a.variant ?? "outline"}
                  size="sm"
                  disabled={a.disabled}
                  onClick={a.onClick}
                >
                  {a.label}
                </Button>
              );
              return a.href ? (
                <Link key={a.label} href={a.href}>
                  {btn}
                </Link>
              ) : (
                <React.Fragment key={a.label}>{btn}</React.Fragment>
              );
            })}
          </div>
        ) : null}
      </div>
    </div>
  );
}
