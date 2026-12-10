"use client";

import { Suspense, useEffect, useState, type FormEvent } from "react";
import { useSearchParams } from "next/navigation";
import { useTranslations } from "next-intl";
import { Check, Copy, ShieldCheck } from "lucide-react";
import { LocaleSwitcher } from "@/components/i18n/locale-switcher";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import {
  activateOperatorMfa,
  enrollOperatorMfa,
  loginOperator,
  type OperatorMfaEnrollResponse,
} from "@/features/operator/api";
import { useRouter } from "@/i18n/navigation";
import { ApiError } from "@/lib/api/client";
import { resolveErrorKey } from "@/lib/api/errors";
import { getSafeRedirectPath } from "@/lib/security/safe-redirect";

export default function OperatorLoginPage() {
  return (
    <Suspense>
      <OperatorLoginContent />
    </Suspense>
  );
}

function OperatorLoginContent() {
  const t = useTranslations("operator");
  const tErrors = useTranslations("errors");
  const router = useRouter();
  const searchParams = useSearchParams();

  const [mode, setMode] = useState<"login" | "enroll">("login");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [totpCode, setTotpCode] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [needsEnrollment, setNeedsEnrollment] = useState(false);
  const [retryCountdown, setRetryCountdown] = useState<number>(0);

  const [enrollData, setEnrollData] = useState<OperatorMfaEnrollResponse | null>(null);
  const [activateCode, setActivateCode] = useState("");
  const [copied, setCopied] = useState(false);
  const [enrollSuccess, setEnrollSuccess] = useState(false);

  useEffect(() => {
    if (retryCountdown <= 0) return;
    const timer = setTimeout(() => setRetryCountdown((c) => Math.max(0, c - 1)), 1000);
    return () => clearTimeout(timer);
  }, [retryCountdown]);

  const submitLogin = async (codeValue = totpCode) => {
    setError(null);
    setNeedsEnrollment(false);
    setSubmitting(true);
    try {
      await loginOperator({
        email: email.trim(),
        password,
        totpCode: codeValue.trim(),
      });
      const rawNext = searchParams.get("next");
      const next = rawNext ? getSafeRedirectPath(rawNext) : "/operator/tenants";
      router.replace(next.startsWith("/operator") ? next : "/operator/tenants");
    } catch (err) {
      if (err instanceof ApiError) {
        if (err.code === "platform.operator_mfa_not_enrolled") {
          setNeedsEnrollment(true);
        }
        if (err.status === 429 && err.retryAfter) {
          setRetryCountdown(err.retryAfter);
        }
        setError(tErrors(resolveErrorKey(err)));
      } else {
        setError(tErrors("http.unknown"));
      }
    } finally {
      setSubmitting(false);
    }
  };

  const handleLoginSubmit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    void submitLogin();
  };

  const handleTotpChange = (val: string) => {
    const digits = val.replace(/\D/g, "").slice(0, 6);
    setTotpCode(digits);
    if (digits.length === 6 && email.trim() && password && !submitting) {
      void submitLogin(digits);
    }
  };

  const handleEnrollStep1 = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setError(null);
    setSubmitting(true);
    try {
      const res = await enrollOperatorMfa({ email: email.trim(), password });
      setEnrollData(res);
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    } finally {
      setSubmitting(false);
    }
  };

  const handleActivateMfa = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    setError(null);
    setSubmitting(true);
    try {
      await activateOperatorMfa({
        email: email.trim(),
        password,
        totpCode: activateCode.trim(),
      });
      setEnrollData(null);
      setActivateCode("");
      setEnrollSuccess(true);
      setMode("login");
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    } finally {
      setSubmitting(false);
    }
  };

  const copySecret = async () => {
    if (!enrollData?.secretBase32) return;
    await navigator.clipboard.writeText(enrollData.secretBase32);
    setCopied(true);
    setTimeout(() => setCopied(false), 2000);
  };

  return (
    <div className="bg-blueprint flex min-h-screen flex-col justify-between px-6 py-8">
      <header className="mx-auto flex w-full max-w-md items-center justify-between">
        <div className="flex items-center gap-2 font-semibold text-foreground">
          <ShieldCheck className="size-5 text-primary" aria-hidden />
          <span>{t("consoleTitle")}</span>
        </div>
        <LocaleSwitcher />
      </header>

      <main className="mx-auto w-full max-w-md py-8">
        <Card className="space-y-5 p-6">
          <div>
            <h1 className="text-h2 text-foreground">
              {mode === "login" ? t("loginTitle") : t("enrollTitle")}
            </h1>
            <p className="mt-1 text-caption text-muted-foreground">
              {mode === "login" ? t("loginSubtitle") : t("enrollStep1")}
            </p>
          </div>

          {enrollSuccess ? <InfoBanner tone="ok">{t("enrollSuccess")}</InfoBanner> : null}

          {error ? (
            <InfoBanner
              tone="danger"
              action={
                needsEnrollment ? (
                  <Button
                    size="sm"
                    variant="outline"
                    onClick={() => {
                      setMode("enroll");
                      setError(null);
                    }}
                  >
                    {t("enrollButton")}
                  </Button>
                ) : null
              }
            >
              <span>{error}</span>
              {retryCountdown > 0 ? (
                <span className="num ms-2">({retryCountdown}s)</span>
              ) : null}
            </InfoBanner>
          ) : null}

          {mode === "login" ? (
            <form onSubmit={handleLoginSubmit} className="space-y-4">
              <Field id="op-email" label={t("emailLabel")} required>
                <Input
                  id="op-email"
                  type="email"
                  autoComplete="username"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  required
                />
              </Field>
              <Field id="op-password" label={t("passwordLabel")} required>
                <Input
                  id="op-password"
                  type="password"
                  autoComplete="current-password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  required
                />
              </Field>
              <Field id="op-totp" label={t("totpLabel")} required>
                <Input
                  id="op-totp"
                  type="text"
                  inputMode="numeric"
                  autoComplete="off"
                  maxLength={6}
                  className="num tracking-widest"
                  value={totpCode}
                  onChange={(e) => handleTotpChange(e.target.value)}
                  placeholder="000000"
                  required
                />
              </Field>
              <Button
                type="submit"
                className="w-full"
                disabled={submitting || retryCountdown > 0 || totpCode.length !== 6}
              >
                {submitting ? t("signingIn") : t("signIn")}
              </Button>
            </form>
          ) : !enrollData ? (
            <form onSubmit={handleEnrollStep1} className="space-y-4">
              <Field id="enroll-email" label={t("emailLabel")} required>
                <Input
                  id="enroll-email"
                  type="email"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  required
                />
              </Field>
              <Field id="enroll-password" label={t("passwordLabel")} required>
                <Input
                  id="enroll-password"
                  type="password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  required
                />
              </Field>
              <div className="flex items-center justify-between gap-2">
                <Button
                  variant="ghost"
                  onClick={() => {
                    setMode("login");
                    setError(null);
                  }}
                >
                  {t("backToLogin")}
                </Button>
                <Button type="submit" disabled={submitting}>
                  {t("enrollButton")}
                </Button>
              </div>
            </form>
          ) : (
            <form onSubmit={handleActivateMfa} className="space-y-4">
              <p className="text-caption text-muted-foreground">{t("enrollStep2")}</p>
              <div className="space-y-2 rounded-md border border-border bg-sand-100/70 p-3">
                <div className="text-overline text-ink-600">{t("secretLabel")}</div>
                <div className="flex items-center justify-between gap-2">
                  <code className="num break-all text-caption font-semibold text-foreground">
                    {enrollData.secretBase32}
                  </code>
                  <Button size="sm" variant="outline" onClick={copySecret}>
                    {copied ? <Check className="size-3.5" /> : <Copy className="size-3.5" />}
                    <span>{copied ? t("copied") : t("copySecret")}</span>
                  </Button>
                </div>
                <div className="text-overline text-ink-600">{t("otpUriLabel")}</div>
                <code className="block break-all text-micro text-muted-foreground">
                  {enrollData.otpAuthUri}
                </code>
              </div>

              <Field id="activate-totp" label={t("totpLabel")} required>
                <Input
                  id="activate-totp"
                  type="text"
                  inputMode="numeric"
                  autoComplete="off"
                  maxLength={6}
                  className="num tracking-widest"
                  value={activateCode}
                  onChange={(e) =>
                    setActivateCode(e.target.value.replace(/\D/g, "").slice(0, 6))
                  }
                  required
                />
              </Field>

              <div className="flex items-center justify-between gap-2">
                <Button
                  variant="ghost"
                  onClick={() => {
                    setEnrollData(null);
                    setMode("login");
                  }}
                >
                  {t("backToLogin")}
                </Button>
                <Button type="submit" disabled={submitting || activateCode.length !== 6}>
                  {t("activateButton")}
                </Button>
              </div>
            </form>
          )}
        </Card>
      </main>

      <footer className="text-center text-micro text-muted-foreground">
        © Bonyan
      </footer>
    </div>
  );
}
