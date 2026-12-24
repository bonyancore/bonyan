"use client";

import { Suspense, useState, type FormEvent } from "react";
import { useSearchParams } from "next/navigation";
import { useLocale, useTranslations } from "next-intl";
import { AlertCircle, Check, Eye, EyeOff, Lock, Phone, User } from "lucide-react";
import { Link, useRouter } from "@/i18n/navigation";
import { ApiError } from "@/lib/api/client";
import { resolveErrorKey } from "@/lib/api/errors";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { LocaleSwitcher } from "@/components/i18n/locale-switcher";
import { BrandMark } from "@/components/marketing/BrandMark";
import {
  acceptInvitationWithBff,
  fetchCurrentUser,
  fetchMyPermissions,
} from "@/features/auth/api";
import { ensureApiAuthConfigured, useAuthStore } from "@/features/auth/store";

export default function AcceptInvitationPage() {
  return (
    <Suspense>
      <AcceptInvitationContent />
    </Suspense>
  );
}

function AcceptInvitationContent() {
  const t = useTranslations("auth");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const isAr = locale === "ar";
  const router = useRouter();
  const searchParams = useSearchParams();
  const setSession = useAuthStore((s) => s.setSession);
  const setAccessToken = useAuthStore((s) => s.setAccessToken);
  const setProjectPermissions = useAuthStore((s) => s.setProjectPermissions);

  const initialToken = searchParams.get("token") ?? "";
  const [token, setToken] = useState(initialToken);
  const [fullNameAr, setFullNameAr] = useState("");
  const [fullNameEn, setFullNameEn] = useState("");
  const [phone, setPhone] = useState("");
  const [password, setPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [showPassword, setShowPassword] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const hasMinLength = password.length >= 12;
  const hasDigit = /\d/.test(password);
  const hasSymbol = /[^A-Za-z0-9]/.test(password);
  const passwordsMatch = confirmPassword.length === 0 || password === confirmPassword;
  const canSubmit =
    token.trim().length > 0 &&
    fullNameAr.trim().length > 0 &&
    hasMinLength &&
    hasDigit &&
    password === confirmPassword;

  const handleSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (!canSubmit) return;

    setError(null);
    setSubmitting(true);

    try {
      ensureApiAuthConfigured();
      const tokens = await acceptInvitationWithBff({
        token: token.trim(),
        password,
        fullNameAr: fullNameAr.trim() || null,
        fullNameEn: fullNameEn.trim() || null,
        phone: phone.trim() || null,
      });
      setAccessToken(tokens.accessToken);
      const user = tokens.user ?? (await fetchCurrentUser());
      setSession(tokens.accessToken, user);
      try {
        const perms = await fetchMyPermissions();
        setProjectPermissions(perms);
      } catch {
        void 0;
      }
      router.replace("/dashboard");
    } catch (err) {
      if (err instanceof ApiError) {
        setError(tErrors(resolveErrorKey(err)));
      } else {
        setError(t("inviteFailed"));
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="bg-blueprint flex min-h-dvh flex-col px-6 py-6 sm:px-12">
      <header className="flex items-center justify-between">
        <div className="flex items-center gap-2.5">
          <span className="flex h-9 w-9 items-center justify-center rounded-md bg-amber-500 text-ink-950 [&_svg]:h-5 [&_svg]:w-5 [&_svg]:fill-current">
            <BrandMark />
          </span>
          <span className="text-h2 font-semibold text-foreground">
            {isAr ? "بنيان" : "Bonyan"}
          </span>
        </div>
        <LocaleSwitcher />
      </header>

      <main className="mx-auto flex w-full max-w-md flex-1 flex-col justify-center py-8">
        <form
          onSubmit={handleSubmit}
          noValidate
          className="flex flex-col gap-4 rounded-lg bg-card p-7 shadow-hair"
        >
          <div className="space-y-1">
            <p className="text-overline font-medium text-ink-600">{t("inviteOverline")}</p>
            <h1 className="page-title text-2xl leading-8">{t("inviteTitle")}</h1>
            <p className="text-caption text-muted-foreground">{t("inviteSubtitle")}</p>
          </div>

          {error ? (
            <div
              role="alert"
              className="flex items-start gap-2 rounded-md border border-danger-700/30 bg-danger-100 p-3 text-caption text-danger-900"
            >
              <AlertCircle className="mt-0.5 h-4 w-4 shrink-0 text-danger-700" aria-hidden="true" />
              <span>{error}</span>
            </div>
          ) : null}

          {!initialToken ? (
            <div className="flex flex-col gap-1.5">
              <label htmlFor="invite-token" className="text-caption font-semibold text-ink-700">
                {t("inviteTokenLabel")}
              </label>
              <input
                id="invite-token"
                type="text"
                required
                dir="ltr"
                value={token}
                onChange={(e) => setToken(e.target.value)}
                placeholder={t("inviteTokenPlaceholder")}
                className="num h-11 w-full rounded-md border border-input bg-card px-3 text-ui text-foreground placeholder:text-ink-600 focus:border-primary focus:outline-none"
              />
            </div>
          ) : null}

          <div className="flex flex-col gap-1.5">
            <label htmlFor="invite-name-ar" className="text-caption font-semibold text-ink-700">
              {t("inviteFullNameArLabel")}
            </label>
            <div className="relative">
              <User
                className="pointer-events-none absolute start-3 top-1/2 h-4 w-4 -translate-y-1/2 text-ink-600"
                aria-hidden="true"
              />
              <input
                id="invite-name-ar"
                type="text"
                required
                value={fullNameAr}
                onChange={(e) => setFullNameAr(e.target.value)}
                className="h-11 w-full rounded-md border border-input bg-card ps-9 pe-3 text-ui text-foreground placeholder:text-ink-600 focus:border-primary focus:outline-none"
              />
            </div>
          </div>

          <div className="flex flex-col gap-1.5">
            <label htmlFor="invite-name-en" className="text-caption font-semibold text-ink-700">
              {t("inviteFullNameEnLabel")}
            </label>
            <input
              id="invite-name-en"
              type="text"
              dir="ltr"
              value={fullNameEn}
              onChange={(e) => setFullNameEn(e.target.value)}
              className="h-11 w-full rounded-md border border-input bg-card px-3 text-start text-ui text-foreground placeholder:text-ink-600 focus:border-primary focus:outline-none"
            />
          </div>

          <div className="flex flex-col gap-1.5">
            <label htmlFor="invite-phone" className="text-caption font-semibold text-ink-700">
              {t("invitePhoneLabel")}
            </label>
            <div className="relative">
              <Phone
                className="pointer-events-none absolute start-3 top-1/2 h-4 w-4 -translate-y-1/2 text-ink-600"
                aria-hidden="true"
              />
              <input
                id="invite-phone"
                type="tel"
                dir="ltr"
                value={phone}
                onChange={(e) => setPhone(e.target.value)}
                className="num h-11 w-full rounded-md border border-input bg-card ps-9 pe-3 text-ui text-foreground placeholder:text-ink-600 focus:border-primary focus:outline-none"
              />
            </div>
          </div>

          <div className="flex flex-col gap-1.5">
            <label htmlFor="invite-password" className="text-caption font-semibold text-ink-700">
              {t("inviteNewPasswordLabel")}
            </label>
            <div className="relative">
              <Lock
                className="pointer-events-none absolute start-3 top-1/2 h-4 w-4 -translate-y-1/2 text-ink-600"
                aria-hidden="true"
              />
              <input
                id="invite-password"
                type={showPassword ? "text" : "password"}
                autoComplete="new-password"
                required
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder={t("invitePasswordPlaceholder")}
                className="h-11 w-full rounded-md border border-input bg-card ps-9 pe-9 text-ui text-foreground placeholder:text-ink-600 focus:border-primary focus:outline-none"
              />
              <button
                type="button"
                onClick={() => setShowPassword((prev) => !prev)}
                aria-label={showPassword ? t("hidePassword") : t("showPassword")}
                className="absolute end-3 top-1/2 -translate-y-1/2 text-ink-600 hover:text-foreground"
              >
                {showPassword ? (
                  <EyeOff className="h-4 w-4" aria-hidden="true" />
                ) : (
                  <Eye className="h-4 w-4" aria-hidden="true" />
                )}
              </button>
            </div>
          </div>

          <div className="flex flex-col gap-1.5">
            <PasswordRule met={hasMinLength} label={t("passwordRuleLength")} />
            <PasswordRule met={hasDigit} label={t("passwordRuleDigit")} />
            <PasswordRule met={hasSymbol} label={t("passwordRuleSymbol")} />
          </div>

          <div className="flex flex-col gap-1.5">
            <label htmlFor="invite-confirm-password" className="text-caption font-semibold text-ink-700">
              {t("inviteConfirmPasswordLabel")}
            </label>
            <input
              id="invite-confirm-password"
              type={showPassword ? "text" : "password"}
              autoComplete="new-password"
              required
              aria-invalid={!passwordsMatch}
              value={confirmPassword}
              onChange={(e) => setConfirmPassword(e.target.value)}
              className={cn(
                "h-11 w-full rounded-md border bg-card px-3 text-ui text-foreground focus:outline-none",
                passwordsMatch
                  ? "border-input focus:border-primary"
                  : "border-danger-700 focus:border-danger-700",
              )}
            />
            {!passwordsMatch ? (
              <p className="text-caption font-semibold text-danger-700">
                {t("passwordMismatch")}
              </p>
            ) : null}
          </div>

          <Button type="submit" disabled={submitting || !canSubmit} className="h-12 w-full">
            {submitting ? t("inviteSubmitting") : t("inviteSubmitButton")}
          </Button>

          <Link
            href="/login"
            className="text-center text-caption font-semibold text-primary hover:underline"
          >
            {t("backToLogin")}
          </Link>
        </form>
      </main>
    </div>
  );
}

function PasswordRule({ met, label }: { met: boolean; label: string }) {
  return (
    <span className="flex items-center gap-2 text-caption text-ink-700">
      <span
        className={cn(
          "flex h-4 w-4 shrink-0 items-center justify-center rounded-full text-white",
          met ? "bg-ok-600" : "bg-sand-500",
        )}
        aria-hidden="true"
      >
        {met ? <Check className="h-2.5 w-2.5" strokeWidth={3} /> : null}
      </span>
      {label}
    </span>
  );
}
