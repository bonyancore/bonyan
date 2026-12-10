"use client";

import { Suspense, useEffect, useState, type FormEvent } from "react";
import { useSearchParams } from "next/navigation";
import { useLocale, useTranslations } from "next-intl";
import { AlertCircle, Eye, EyeOff, KeyRound, Lock, Mail } from "lucide-react";
import { useRouter } from "@/i18n/navigation";
import { ApiError } from "@/lib/api/client";
import { resolveErrorKey } from "@/lib/api/errors";
import { getSafeRedirectPath } from "@/lib/security/safe-redirect";
import { Button } from "@/components/ui/button";
import { InfoBanner } from "@/components/ui/info-banner";
import { LocaleSwitcher } from "@/components/i18n/locale-switcher";
import { BrandMark, RichText } from "@/components/marketing/BrandMark";
import { fetchCurrentUser, fetchMyPermissions, loginWithBff } from "@/features/auth/api";
import { ensureApiAuthConfigured, useAuthStore } from "@/features/auth/store";
import "../(marketing)/marketing.css";

const TENANT_MFA_ENABLED = process.env.NEXT_PUBLIC_TENANT_MFA === "true";

export default function LoginPage() {
  return (
    <Suspense>
      <LoginContent />
    </Suspense>
  );
}

function LoginContent() {
  const t = useTranslations("auth");
  const tErrors = useTranslations("errors");
  const locale = useLocale();
  const isAr = locale === "ar";
  const router = useRouter();
  const searchParams = useSearchParams();
  const status = useAuthStore((s) => s.status);
  const setSession = useAuthStore((s) => s.setSession);
  const setAccessToken = useAuthStore((s) => s.setAccessToken);
  const setProjectPermissions = useAuthStore((s) => s.setProjectPermissions);

  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [showPassword, setShowPassword] = useState(false);
  const [mfaCode, setMfaCode] = useState("");
  const [showMfa, setShowMfa] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const isExpired = searchParams.get("reason") === "expired";
  const isLogoutUnconfirmed = searchParams.get("reason") === "logout_unconfirmed";

  useEffect(() => {
    if (status === "authenticated") {
      router.replace(getSafeRedirectPath(searchParams.get("next")));
    }
  }, [status, router, searchParams]);

  const handleSubmit = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setError(null);
    setSubmitting(true);

    try {
      ensureApiAuthConfigured();
      const tokens = await loginWithBff({
        email: email.trim(),
        password,
        ...(TENANT_MFA_ENABLED && mfaCode.trim() ? { mfaCode: mfaCode.trim() } : {}),
      });
      setAccessToken(tokens.accessToken);
      const user = tokens.user ?? (await fetchCurrentUser());
      setSession(tokens.accessToken, user);
      try {
        const perms = await fetchMyPermissions();
        setProjectPermissions(perms);
      } catch {
        return;
      }

      const next = getSafeRedirectPath(searchParams.get("next"));
      router.replace(next);
    } catch (err) {
      if (err instanceof ApiError) {
        setError(tErrors(resolveErrorKey(err)));
      } else {
        setError(t("loginFailed"));
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="grid min-h-screen grid-cols-1 bg-background lg:grid-cols-12">
      {/* Form Side — (app) design system */}
      <main className="flex flex-col justify-between bg-card px-6 py-6 sm:px-12 lg:col-span-7">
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

        <div className="mx-auto w-full max-w-md py-10">
          <div className="mb-7">
            <div className="flex items-center gap-2.5">
              <span className="h-7 w-1 rounded-full bg-amber-500" aria-hidden="true" />
              <h1 className="text-h1 text-foreground">{t("signInTitle")}</h1>
            </div>
            <p className="mt-1.5 text-caption text-muted-foreground">
              {t("signInSubtitle")}
            </p>
          </div>

          {isExpired && !error ? (
            <InfoBanner tone="warn" className="mb-5">
              {t("sessionExpired")}
            </InfoBanner>
          ) : null}

          {isLogoutUnconfirmed && !error ? (
            <InfoBanner tone="warn" className="mb-5">
              {t("logoutUnconfirmed")}
            </InfoBanner>
          ) : null}

          {error ? (
            <div
              role="alert"
              className="mb-5 flex items-start gap-2 rounded-md border border-danger-700/30 bg-danger-100 p-3 text-caption text-danger-900"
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
                  className="w-full rounded-md border border-border bg-white py-2.5 ps-9 pe-3 text-ui text-foreground placeholder:text-muted-foreground focus:border-primary focus:outline-none"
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
                  type={showPassword ? "text" : "password"}
                  autoComplete="current-password"
                  required
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  className="w-full rounded-md border border-border bg-white py-2.5 ps-9 pe-9 text-ui text-foreground placeholder:text-muted-foreground focus:border-primary focus:outline-none"
                />
                <button
                  type="button"
                  onClick={() => setShowPassword((prev) => !prev)}
                  aria-label={showPassword ? "Hide password" : "Show password"}
                  className="absolute end-3 top-1/2 -translate-y-1/2 text-muted-foreground hover:text-foreground"
                >
                  {showPassword ? (
                    <EyeOff className="h-4 w-4" aria-hidden="true" />
                  ) : (
                    <Eye className="h-4 w-4" aria-hidden="true" />
                  )}
                </button>
              </div>
            </div>

            {TENANT_MFA_ENABLED ? (
              showMfa ? (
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
                      className="w-full rounded-md border border-border bg-background py-2.5 ps-9 pe-3 text-ui text-foreground placeholder:text-muted-foreground focus:border-primary focus:outline-none"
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
              )
            ) : null}

            <Button
              type="submit"
              disabled={submitting || !email.trim() || !password}
              className="w-full py-2.5"
            >
              {submitting ? t("signingIn") : t("signInButton")}
            </Button>
          </form>
        </div>

        <footer className="flex items-center justify-end gap-4 text-micro text-muted-foreground">
          <span>© {isAr ? "بنيان" : "Bonyan"}</span>
        </footer>
      </main>

      {/* Dark Blueprint Showcase Side */}
      <aside className="relative hidden flex-col justify-between overflow-hidden bg-ink-950 p-10 text-white lg:col-span-5 lg:flex">
        <div
          className="pointer-events-none absolute inset-0 bg-[linear-gradient(to_right,rgba(255,255,255,0.04)_1px,transparent_1px),linear-gradient(to_bottom,rgba(255,255,255,0.04)_1px,transparent_1px)] bg-[size:32px_32px]"
          aria-hidden="true"
        />

        {/* Money Loop Preview Cards */}
        <div className="relative z-10 space-y-3 pt-4">
          <div className="rounded-lg border border-white/15 bg-ink-900/75 p-4">
            <p className="text-caption font-medium text-white/80">
              <RichText text={isAr ? "طلب موقع · SR-0087" : "Site Request · SR-0087"} />
            </p>
            <div className="mt-2 h-1.5 w-3/4 rounded-full bg-amber-500" />
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div className="rounded-lg border border-white/15 bg-ink-900/75 p-4">
              <p className="text-caption font-medium text-white/80">
                <RichText text={isAr ? "أمر شراء · PO-1068" : "Purchase Order · PO-1068"} />
              </p>
            </div>
            <div className="rounded-lg border border-white/15 bg-ink-900/75 p-4">
              <p className="text-caption font-medium text-white/80">
                <RichText text={isAr ? "استلام · GRN-0412" : "Receipt · GRN-0412"} />
              </p>
            </div>
          </div>
          <div className="w-2/3 rounded-lg border border-amber-500 bg-ink-900/90 p-4">
            <p className="text-caption font-medium text-amber-500">
              <RichText text={isAr ? "مستخلص · PA-07" : "Certificate · PA-07"} />
            </p>
          </div>
        </div>

        {/* Bottom Copy & Badges */}
        <div className="relative z-10 space-y-4">
          <div className="h-0.5 w-8 bg-amber-500" aria-hidden="true" />
          <h2 className="text-h1 leading-tight text-white">
            {isAr
              ? "من طلب الموقع حتى المستخلص، سجل واحد مترابط."
              : "From site request to certificate, one connected ledger."}
          </h2>
          <p className="text-caption leading-relaxed text-ink-300">
            {isAr
              ? "الطلب وأمر الشراء والاستلام والدفعة تتصل ببعضها، فيعرف كل شخص ما ينتظره دون أن يسأل."
              : "Requests, purchase orders, deliveries, and payments link together so every team knows what is next."}
          </p>
          <div className="flex flex-wrap gap-2 pt-2">
            {(isAr
              ? ["يعمل دون اتصال في الموقع", "عربي وإنجليزي", "صلاحيات حسب الدور"]
              : ["Works offline on site", "Arabic & English", "Role-based access"]
            ).map((badge) => (
              <span
                key={badge}
                className="rounded border border-white/10 bg-ink-900/80 px-2.5 py-1 text-micro text-ink-300"
              >
                {badge}
              </span>
            ))}
          </div>
        </div>
      </aside>
    </div>
  );
}
