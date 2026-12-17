"use client";

import { useEffect, useState, type FormEvent, type ReactNode } from "react";
import * as Dialog from "@radix-ui/react-dialog";
import { useQueryClient } from "@tanstack/react-query";
import { Building2, Layers, LogOut, PackageCheck } from "lucide-react";
import { useTranslations } from "next-intl";
import { LocaleSwitcher } from "@/components/i18n/locale-switcher";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { StatusChip } from "@/components/ui/status-chip";
import { Link, usePathname, useRouter } from "@/i18n/navigation";
import { resolveErrorKey } from "@/lib/api/errors";
import { cn } from "@/lib/utils";
import { loginOperator, logoutOperator } from "./api";
import { useOperatorSession } from "./queries";

const OPERATOR_NAV = [
  { key: "navTenants", href: "/operator/tenants", icon: Building2 },
  { key: "navPlans", href: "/operator/plans", icon: Layers },
  { key: "navCatalog", href: "/operator/catalog", icon: PackageCheck },
] as const;

export function OperatorShell({ children }: { children: ReactNode }) {
  const t = useTranslations("operator");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const pathname = usePathname();
  const router = useRouter();
  const qc = useQueryClient();

  const { data: session, isLoading, isError, refetch } = useOperatorSession();
  const [secondsLeft, setSecondsLeft] = useState<number | null>(null);
  const [reauthOpen, setReauthOpen] = useState(false);
  const [password, setPassword] = useState("");
  const [totpCode, setTotpCode] = useState("");
  const [reauthError, setReauthError] = useState<string | null>(null);
  const [reauthSubmitting, setReauthSubmitting] = useState(false);

  useEffect(() => {
    if (isError) {
      router.replace("/operator/login");
    }
  }, [isError, router]);

  useEffect(() => {
    if (!session?.expiresAt) {
      return;
    }
    const tick = () => {
      const remaining = Math.max(0, Math.floor((session.expiresAt - Date.now()) / 1000));
      setSecondsLeft(remaining);
      if (remaining === 0) {
        setReauthOpen(true);
      }
    };
    tick();
    const id = setInterval(tick, 1000);
    return () => clearInterval(id);
  }, [session?.expiresAt]);

  const handleLogout = async () => {
    await logoutOperator();
    qc.removeQueries({ queryKey: ["operator"] });
    router.replace("/operator/login");
  };

  const handleReauth = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (!session?.email) return;
    setReauthError(null);
    setReauthSubmitting(true);
    try {
      await loginOperator({
        email: session.email,
        password,
        totpCode: totpCode.trim(),
      });
      setPassword("");
      setTotpCode("");
      setReauthOpen(false);
      await refetch();
    } catch (err) {
      setReauthError(tErrors(resolveErrorKey(err)));
    } finally {
      setReauthSubmitting(false);
    }
  };

  if (isLoading || !session) {
    return (
      <div
        role="status"
        aria-live="polite"
        className="bg-blueprint flex min-h-dvh items-center justify-center"
      >
        <div className="size-7 animate-spin rounded-full border-2 border-border border-t-primary" />
        <span className="sr-only">{tCommon("loading")}</span>
      </div>
    );
  }

  const isExpiringSoon = secondsLeft !== null && secondsLeft <= 120;
  const formattedCountdown =
    secondsLeft !== null
      ? `${Math.floor(secondsLeft / 60)}:${String(secondsLeft % 60).padStart(2, "0")}`
      : "";

  return (
    <div className="bg-blueprint flex min-h-dvh">
      <aside className="sticky top-0 hidden h-dvh w-22 shrink-0 flex-col items-center gap-4 bg-sidebar py-5 md:flex">
        <Link
          href="/operator/tenants"
          aria-label={t("consoleTitle")}
          className="grid size-10.5 place-items-center rounded-md bg-sidebar-primary text-sidebar-primary-foreground"
        >
          <svg viewBox="0 0 24 24" fill="currentColor" aria-hidden className="size-6">
            <path d="M4 3h16v4H14v10h6v4H4v-4h6V7H4z" />
          </svg>
        </Link>

        <nav aria-label={t("consoleTitle")} className="flex flex-col gap-1.5">
          {OPERATOR_NAV.map(({ key, href, icon: Icon }) => {
            const active = pathname === href || pathname.startsWith(`${href}/`);
            return (
              <Link
                key={key}
                href={href}
                aria-current={active ? "page" : undefined}
                className={cn(
                  "relative flex w-18 flex-col items-center gap-1 rounded-md pt-2.5 pb-2 text-[11.5px] leading-3.5 font-medium text-sidebar-foreground transition-colors hover:bg-sidebar-accent hover:text-sidebar-accent-foreground",
                  active &&
                    "bg-sidebar-accent font-semibold text-sidebar-accent-foreground after:absolute after:inset-y-2.5 after:-inset-e-2 after:w-0.75 after:bg-sidebar-primary",
                )}
              >
                <Icon size={22} strokeWidth={1.5} />
                {t(key)}
              </Link>
            );
          })}
        </nav>

        <span
          role="img"
          aria-label={session.email}
          title={session.email}
          className="mt-auto grid size-10 place-items-center rounded-full bg-accent text-[15px] font-bold text-accent-foreground"
        >
          {session.email.charAt(0).toUpperCase()}
        </span>
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex min-h-14 items-center justify-between gap-3 border-b bg-card px-4 sm:px-6">
          <div className="flex min-w-0 items-center gap-3">
            <span className="truncate font-semibold text-foreground">{session.email}</span>
            <span className="hidden items-center gap-2 sm:flex">
              {session.roles.map((role) => (
                <StatusChip key={role} tone="primary">
                  {role}
                </StatusChip>
              ))}
            </span>
          </div>

          <div className="flex items-center gap-3">
            {secondsLeft !== null ? (
              <Button size="sm" variant="outline" onClick={() => setReauthOpen(true)}>
                <span className={cn("num", isExpiringSoon ? "text-warn-900" : "text-foreground")}>
                  {t("sessionCountdown", { time: formattedCountdown })}
                </span>
              </Button>
            ) : null}
            <LocaleSwitcher />
            <Button size="sm" variant="ghost" onClick={handleLogout}>
              <LogOut className="size-4" aria-hidden />
              <span>{t("logout")}</span>
            </Button>
          </div>
        </header>

        <nav
          aria-label={t("consoleTitle")}
          className="flex items-stretch gap-1 overflow-x-auto border-b bg-card px-2 md:hidden"
        >
          {OPERATOR_NAV.map(({ key, href, icon: Icon }) => {
            const active = pathname === href || pathname.startsWith(`${href}/`);
            return (
              <Link
                key={key}
                href={href}
                aria-current={active ? "page" : undefined}
                className={cn(
                  "-mb-px inline-flex shrink-0 items-center gap-1.5 border-b-2 border-transparent px-3 py-2.5 text-caption font-medium text-ink-700 transition-colors hover:text-foreground",
                  active && "border-primary font-semibold text-primary",
                )}
              >
                <Icon size={16} strokeWidth={1.6} />
                {t(key)}
              </Link>
            );
          })}
        </nav>

        <main className="flex flex-col gap-4 px-4 py-5 sm:gap-6 sm:px-8 sm:py-6">{children}</main>
      </div>

      <Dialog.Root open={reauthOpen} onOpenChange={setReauthOpen}>
        <Dialog.Portal>
          <Dialog.Overlay className="fixed inset-0 z-50 bg-ink-950/40 backdrop-blur-[1px]" />
          <Dialog.Content className="fixed start-1/2 top-1/2 z-50 w-[calc(100%-2rem)] max-w-md -translate-x-1/2 -translate-y-1/2 rounded-lg bg-card p-6 text-card-foreground shadow-lg outline-none rtl:translate-x-1/2">
            <Dialog.Title className="text-h2 text-foreground">{t("reauthTitle")}</Dialog.Title>
            <Dialog.Description className="mt-1 text-caption text-muted-foreground">
              {t("reauthDescription")}
            </Dialog.Description>
            <form onSubmit={handleReauth} className="mt-4 space-y-4">
              {reauthError ? <InfoBanner tone="danger">{reauthError}</InfoBanner> : null}
              <Field id="reauth-password" label={t("passwordLabel")} required>
                <Input
                  id="reauth-password"
                  type="password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  required
                />
              </Field>
              <Field id="reauth-totp" label={t("totpLabel")} required>
                <Input
                  id="reauth-totp"
                  type="text"
                  inputMode="numeric"
                  autoComplete="off"
                  maxLength={6}
                  className="num tracking-widest"
                  value={totpCode}
                  onChange={(e) =>
                    setTotpCode(e.target.value.replace(/\D/g, "").slice(0, 6))
                  }
                  required
                />
              </Field>
              <div className="flex justify-end gap-2">
                <Button type="button" variant="outline" onClick={() => setReauthOpen(false)}>
                  {tCommon("cancel")}
                </Button>
                <Button type="submit" disabled={reauthSubmitting || totpCode.length !== 6}>
                  {t("signIn")}
                </Button>
              </div>
            </form>
          </Dialog.Content>
        </Dialog.Portal>
      </Dialog.Root>
    </div>
  );
}
