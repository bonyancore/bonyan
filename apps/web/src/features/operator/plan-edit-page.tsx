"use client";

import { useTranslations } from "next-intl";
import { buttonVariants } from "@/components/ui/button";
import { InfoBanner } from "@/components/ui/info-banner";
import { Link } from "@/i18n/navigation";
import { useOperatorSession, usePlans } from "./queries";
import { PlanEditor } from "./plan-editor";

export function PlanEditPage({ code }: { code: string }) {
  const t = useTranslations("operator");
  const { data: session } = useOperatorSession();
  const { data: plans = [], isLoading } = usePlans(session?.operatorId);

  if (isLoading) {
    return <div className="h-64 animate-pulse rounded-lg bg-hover" />;
  }

  const plan = plans.find((item) => item.code === code);
  if (!plan) {
    return (
      <div className="space-y-4">
        <InfoBanner tone="danger" title={t("planNotFound")} />
        <Link href="/operator/plans" className={buttonVariants({ variant: "outline" })}>
          {t("backToPlans")}
        </Link>
      </div>
    );
  }

  return <PlanEditor plan={plan} />;
}
