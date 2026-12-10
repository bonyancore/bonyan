"use client";

import { createContext, useContext, type ReactNode } from "react";
import { Lock } from "lucide-react";
import { useTranslations } from "next-intl";
import { Card } from "@/components/ui/card";
import { InfoBanner } from "@/components/ui/info-banner";
import { useModuleEntitlement } from "./queries";
import type { EffectiveEntitlementStatus } from "./types";

const ModuleReadOnlyContext = createContext(false);

export function useModuleReadOnly(): boolean {
  return useContext(ModuleReadOnlyContext);
}

export function LockedModule({
  status = "NotEnabled",
}: {
  status?: Extract<EffectiveEntitlementStatus, "NotEnabled" | "Suspended">;
}) {
  const t = useTranslations("entitlements");

  return (
    <Card className="mx-auto my-10 max-w-md p-6 text-center">
      <div className="mx-auto mb-3 flex size-11 items-center justify-center rounded-full bg-sand-200 text-ink-700">
        <Lock className="size-5" aria-hidden />
      </div>
      <h2 className="text-h2 text-foreground">{t("lockedTitle")}</h2>
      <p className="mt-2 text-ui text-muted-foreground">
        {status === "Suspended" ? t("lockedSuspended") : t("lockedNotEnabled")}
      </p>
    </Card>
  );
}

export function ModuleGate({
  moduleCode,
  children,
}: {
  moduleCode: string;
  children: ReactNode;
}) {
  const t = useTranslations("entitlements");
  const mod = useModuleEntitlement(moduleCode);

  if (!mod) {
    return <>{children}</>;
  }

  if (mod.effectiveStatus === "NotEnabled" || mod.effectiveStatus === "Suspended") {
    return <LockedModule status={mod.effectiveStatus} />;
  }

  if (mod.effectiveStatus === "ReadOnly") {
    return (
      <ModuleReadOnlyContext.Provider value={true}>
        <div data-readonly="true" className="space-y-4">
          <InfoBanner tone="warn">{t("readOnlyBanner")}</InfoBanner>
          {children}
        </div>
      </ModuleReadOnlyContext.Provider>
    );
  }

  return <>{children}</>;
}
