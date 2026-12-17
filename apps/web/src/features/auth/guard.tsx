"use client";

import { useEffect, type ReactNode } from "react";
import { ShieldAlert } from "lucide-react";
import { useTranslations } from "next-intl";
import { usePathname, useRouter } from "@/i18n/navigation";
import { useAuth } from "./auth-provider";

export function RequireAuth({ children }: { children: ReactNode }) {
  const { isAuthenticated, isLoading } = useAuth();
  const t = useTranslations("auth");
  const router = useRouter();
  const pathname = usePathname();

  useEffect(() => {
    if (!isLoading && !isAuthenticated) {
      const next = pathname && pathname !== "/login" ? `?next=${encodeURIComponent(pathname)}` : "";
      router.replace(`/login${next}`);
    }
  }, [isLoading, isAuthenticated, pathname, router]);

  if (isLoading) {
    return (
      <div
        className="flex min-h-[60vh] items-center justify-center p-6"
        role="status"
        aria-live="polite"
      >
        <div className="flex flex-col items-center gap-3 text-muted-foreground">
          <div className="h-7 w-7 animate-spin rounded-full border-2 border-border border-t-primary" />
          <span className="text-caption">{t("loadingSession")}</span>
        </div>
      </div>
    );
  }

  if (!isAuthenticated) {
    return null;
  }

  return <>{children}</>;
}

export function RequirePermission({
  permission,
  children,
}: {
  permission: string | readonly string[];
  children: ReactNode;
}) {
  const { can, isLoading } = useAuth();
  const t = useTranslations("auth");

  if (isLoading) {
    return null;
  }

  const allowed = Array.isArray(permission)
    ? permission.some((p) => can(p))
    : can(permission as string);

  if (!allowed) {
    return (
      <div
        role="alert"
        className="mx-auto my-10 max-w-md rounded-lg border border-border bg-card p-6 text-center shadow-sm"
      >
        <div className="mx-auto mb-3 flex h-10 w-10 items-center justify-center rounded-full bg-danger-100 text-danger-700">
          <ShieldAlert className="h-5 w-5" aria-hidden="true" />
        </div>
        <h2 className="text-h2 text-foreground">{t("forbiddenTitle")}</h2>
        <p className="mt-1 text-caption text-muted-foreground">
          {t("forbiddenDescription")}
        </p>
      </div>
    );
  }

  return <>{children}</>;
}
