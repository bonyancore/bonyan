"use client";

import { useEffect, useState } from "react";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { ApiError } from "@/lib/api/client";

export function OperatorRetryButton({
  error,
  onRetry,
}: {
  error: unknown;
  onRetry: () => void;
}) {
  const t = useTranslations("operator");
  const tCommon = useTranslations("common");
  const retryAfter = error instanceof ApiError ? error.retryAfter : undefined;
  const initialSeconds = retryAfter && retryAfter > 0 ? retryAfter : 0;

  const [trackedError, setTrackedError] = useState<unknown>(error);
  const [secondsLeft, setSecondsLeft] = useState<number>(initialSeconds);

  if (error !== trackedError) {
    setTrackedError(error);
    setSecondsLeft(initialSeconds);
  }

  useEffect(() => {
    if (secondsLeft <= 0) {
      return;
    }
    const id = setInterval(() => {
      setSecondsLeft((prev) => (prev <= 1 ? 0 : prev - 1));
    }, 1000);
    return () => clearInterval(id);
  }, [secondsLeft]);

  return (
    <Button
      size="sm"
      variant="outline"
      disabled={secondsLeft > 0}
      onClick={onRetry}
    >
      {secondsLeft > 0
        ? t("retryAfterCountdown", { seconds: secondsLeft })
        : tCommon("retry")}
    </Button>
  );
}
