"use client";

import { useState, type FormEvent } from "react";
import { useSearchParams } from "next/navigation";
import { useTranslations } from "next-intl";
import { Lock, Mail, KeyRound, AlertCircle } from "lucide-react";
import { useRouter } from "@/i18n/navigation";
import { ApiError } from "@/lib/api/client";
import { getSafeRedirectPath } from "@/lib/security/safe-redirect";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { LocaleSwitcher } from "@/components/i18n/locale-switcher";
import { fetchCurrentUser, loginWithBff } from "@/features/auth/api";
import { ensureApiAuthConfigured, useAuthStore } from "@/features/auth/store";

export default function LoginPage() {
  const t = useTranslations("auth");
  const router = useRouter();
  const searchParams = useSearchParams();
  const setSession = useAuthStore((s) => s.setSession);
  const setAccessToken = useAuthStore((s) => s.setAccessToken);

  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [mfaCode, setMfaCode] = useState("");
  const [showMfa, setShowMfa] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const handleSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setError(null);
    setSubmitting(true);

    try {
      ensureApiAuthConfigured();
      const tokens = await loginWithBff({
        email: email.trim(),
        password,
        ...(mfaCode.trim() ? { mfaCode: mfaCode.trim() } : {}),
      });
      setAccessToken(tokens.accessToken);
      const user = await fetchCurrentUser();
      setSession(tokens.accessToken, user);

      const next = getSafeRedirectPath(searchParams.get("next"));
      router.replace(next);
    } catch (err) {
      if (err instanceof ApiError) {
        setError(err.problem.detail ?? err.problem.title ?? t("loginFailed"));
      } else {
        setError(t("loginFailed"));
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <main className="flex min-h-screen flex-col items-center justify-center bg-background px-4 py-12">
      <div className="mb-6 flex w-full max-w-md items-center justify-between">
        <div className="flex items-center gap-2">
          <span className="inline-block h-3 w-3 rounded-xs bg-amber-500" aria-hidden="true" />
          <span className="text-h2 text-foreground">Bonyan</span>
        </div>
        <LocaleSwitcher />
      </div>

      <Card className="w-full max-w-md border border-border bg-card p-6 shadow-sm">
        <div className="mb-6">
          <h1 className="text-h1 text-foreground">{t("signInTitle")}</h1>
          <p className="mt-1 text-caption text-muted-foreground">
            {t("signInSubtitle")}
          </p>
        </div>

        {error ? (
          <div
            role="alert"
            className="mb-4 flex items-start gap-2 rounded-md border border-danger-700/30 bg-danger-100 p-3 text-caption text-danger-900"
          >
            <AlertCircle className="mt-0.5 h-4 w-4 shrink-0 text-danger-700" aria-hidden="true" />
            <span>{error}</span>
          </div>
        ) : null}

        <form onSubmit={handleSubmit} className="space-y-4" noValidate>
          <div>
            <label
              htmlFor="login-email"
              className="mb-1.5 block text-caption font-medium text-foreground"
            >
              {t("emailLabel")}
            </label>
            <div className="relative">
              <Mail
                className="pointer-events-none absolute start-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
                aria-hidden="true"
              />
              <input
                id="login-email"
                type="email"
                autoComplete="email"
                required
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                placeholder={t("emailPlaceholder")}
                className="w-full rounded-md border border-border bg-background py-2 ps-9 pe-3 text-ui text-foreground placeholder:text-muted-foreground focus:border-primary focus:outline-none"
              />
            </div>
          </div>

          <div>
            <label
              htmlFor="login-password"
              className="mb-1.5 block text-caption font-medium text-foreground"
            >
              {t("passwordLabel")}
            </label>
            <div className="relative">
              <Lock
                className="pointer-events-none absolute start-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
                aria-hidden="true"
              />
              <input
                id="login-password"
                type="password"
                autoComplete="current-password"
                required
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                className="w-full rounded-md border border-border bg-background py-2 ps-9 pe-3 text-ui text-foreground placeholder:text-muted-foreground focus:border-primary focus:outline-none"
              />
            </div>
          </div>

          {showMfa ? (
            <div>
              <label
                htmlFor="login-mfa"
                className="mb-1.5 block text-caption font-medium text-foreground"
              >
                {t("mfaLabel")}
              </label>
              <div className="relative">
                <KeyRound
                  className="pointer-events-none absolute start-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
                  aria-hidden="true"
                />
                <input
                  id="login-mfa"
                  type="text"
                  inputMode="numeric"
                  autoComplete="one-time-code"
                  value={mfaCode}
                  onChange={(e) => setMfaCode(e.target.value)}
                  placeholder="000000"
                  className="w-full rounded-md border border-border bg-background py-2 ps-9 pe-3 text-ui text-foreground placeholder:text-muted-foreground focus:border-primary focus:outline-none"
                />
              </div>
            </div>
          ) : (
            <button
              type="button"
              onClick={() => setShowMfa(true)}
              className="text-caption text-primary hover:underline"
            >
              {t("haveMfaCode")}
            </button>
          )}

          <Button
            type="submit"
            disabled={submitting || !email.trim() || !password}
            className="w-full"
          >
            {submitting ? t("signingIn") : t("signInButton")}
          </Button>
        </form>
      </Card>
    </main>
  );
}
