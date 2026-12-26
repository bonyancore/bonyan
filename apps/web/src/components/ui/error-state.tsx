import * as React from "react";
import { RefreshCw, AlertTriangle } from "lucide-react";
import { Button } from "./button";
import { Card } from "./card";
import { cn } from "@/lib/utils";

export interface ErrorStateProps extends React.HTMLAttributes<HTMLDivElement> {
  title?: string;
  description?: React.ReactNode;
  onRetry?: () => void;
  retryLabel?: string;
}

export function ErrorState({
  title = "Something went wrong",
  description,
  onRetry,
  retryLabel = "Retry",
  className,
  ...props
}: ErrorStateProps) {
  return (
    <Card
      className={cn(
        "flex flex-col items-center justify-center gap-2 px-6 py-10 text-center",
        className,
      )}
      {...props}
    >
      <div className="text-danger-700">
        <AlertTriangle className="size-6" aria-hidden />
      </div>
      <h2 className="text-h2 text-foreground">{title}</h2>
      {description ? (
        <p className="max-w-md text-caption text-muted-foreground">{description}</p>
      ) : null}
      {onRetry ? (
        <div className="mt-2">
          <Button variant="outline" size="sm" onClick={onRetry}>
            <RefreshCw className="size-3.5" aria-hidden />
            {retryLabel}
          </Button>
        </div>
      ) : null}
    </Card>
  );
}
