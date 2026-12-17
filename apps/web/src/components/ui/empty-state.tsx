import * as React from "react";
import { Link } from "@/i18n/navigation";
import { Button } from "./button";
import { Card } from "./card";
import { cn } from "@/lib/utils";

export interface EmptyStateNextStep {
  label: string;
  href?: string;
  onClick?: () => void;
}

export interface EmptyStateProps extends React.HTMLAttributes<HTMLDivElement> {
  icon?: React.ReactNode;
  title: string;
  description?: string;
  action?: React.ReactNode;
  nextStep?: EmptyStateNextStep;
}

export function EmptyState({
  icon,
  title,
  description,
  action,
  nextStep,
  className,
  ...props
}: EmptyStateProps) {
  return (
    <Card
      className={cn(
        "flex flex-col items-center justify-center gap-2 px-6 py-10 text-center",
        className,
      )}
      {...props}
    >
      {icon ? <div className="text-muted-foreground">{icon}</div> : null}
      <h2 className="text-h2 text-foreground">{title}</h2>
      {description ? (
        <p className="max-w-md text-caption text-muted-foreground">{description}</p>
      ) : null}
      {action ? <div className="mt-2">{action}</div> : null}
      {nextStep ? (
        <div className="mt-2">
          {nextStep.href ? (
            <Link href={nextStep.href}>
              <Button size="sm">{nextStep.label}</Button>
            </Link>
          ) : (
            <Button size="sm" onClick={nextStep.onClick}>
              {nextStep.label}
            </Button>
          )}
        </div>
      ) : null}
    </Card>
  );
}
