import { useTranslations } from "next-intl";
import { Card } from "@/components/ui/card";
import { StatusChip } from "@/components/ui/status-chip";
import { cn } from "@/lib/utils";

export interface UnderDevelopmentProps {
  title?: string;
  description?: string;
  plannedActions?: readonly string[];
  compact?: boolean;
  className?: string;
}

export function UnderDevelopment({
  title,
  description,
  plannedActions,
  compact = false,
  className,
}: UnderDevelopmentProps) {
  const t = useTranslations("buildStatus");

  return (
    <Card
      className={cn(
        "flex flex-col gap-3",
        compact ? "p-4" : "p-8",
        className,
      )}
    >
      <div className="flex flex-wrap items-center gap-2.5">
        <StatusChip tone="neutral">{t("development")}</StatusChip>
        <h2 className="text-h2 font-semibold text-foreground">
          {title ?? t("underDevTitle")}
        </h2>
      </div>
      <p className="max-w-2xl text-caption text-muted-foreground">
        {description ?? t("underDevDescription")}
      </p>
      {plannedActions && plannedActions.length > 0 ? (
        <div className="space-y-1.5 border-t pt-3">
          <p className="text-micro font-semibold text-ink-700">
            {t("plannedActionsLabel")}
          </p>
          <ul className="space-y-1 text-caption text-ink-700">
            {plannedActions.map((action) => (
              <li key={action}>• {action}</li>
            ))}
          </ul>
        </div>
      ) : null}
    </Card>
  );
}
