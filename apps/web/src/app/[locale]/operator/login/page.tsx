"use client";

import { Suspense, useEffect, useState, type FormEvent } from "react";
import { useSearchParams } from "next/navigation";
import { useTranslations } from "next-intl";
import { ShieldCheck } from "lucide-react";
import { LocaleSwitcher } from "@/components/i18n/locale-switcher";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { loginOperator } from "@/features/operator/api";
import { Link, useRouter } from "@/i18n/navigation";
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

  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [totpCode, setTotpCode] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [needsEnrollment, setNeedsEnrollment] = useState(false);
  const [retryCountdown, setRetryCountdown] = useState(0);

  useEffect(() => {
    if (retryCountdown <= 0) return;
    const timer = setTimeout(() => setRetryCountdown((count) => Math.max(0, count - 1)), 1000);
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

  const handleLoginSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    void submitLogin();
  };

  const handleTotpChange = (value: string) => {
    const digits = value.replace(/\D/g, "").slice(0, 6);
    setTotpCode(digits);
    if (digits.length === 6 && email.trim() && password && !submitting) {
      void submitLogin(digits);
    }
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
            <h1 className="text-h2 text-foreground">{t("loginTitle")}</h1>
            <p className="mt-1 text-caption text-muted-foreground">{t("loginSubtitle")}</p>
          </div>

          {error ? (
            <InfoBanner
              tone="danger"
              action={
                needsEnrollment ? (
                  <Link href="/operator/mfa" className="text-caption font-semibold underline">
                    {t("enrollButton")}
                  </Link>
                ) : null
              }
            >
              <span>{error}</span>
              {retryCountdown > 0 ? <span className="num ms-2">({retryCountdown}s)</span> : null}
            </InfoBanner>
          ) : null}

          <form onSubmit={handleLoginSubmit} className="space-y-4">
            <Field id="op-email" label={t("emailLabel")} required>
              <Input
                id="op-email"
                type="email"
                autoComplete="username"
                dir="ltr"
                className="num font-mono"
                value={email}
                onChange={(event) => setEmail(event.target.value)}
                required
              />
            </Field>
            <Field id="op-password" label={t("passwordLabel")} required>
              <Input
                id="op-password"
                type="password"
                autoComplete="current-password"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
                required
              />
            </Field>
            <Field id="op-totp" label={t("totpLabel")} required>
              <Input
                id="op-totp"
                type="text"
                inputMode="numeric"
                autoComplete="one-time-code"
                maxLength={6}
                className="num tracking-widest"
                dir="ltr"
                value={totpCode}
                onChange={(event) => handleTotpChange(event.target.value)}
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

          <div className="text-center">
            <Link href="/operator/mfa" className="text-caption text-primary underline">
              {t("enrollButton")}
            </Link>
          </div>
        </Card>
      </main>

      <footer className="text-center text-micro text-muted-foreground">© {t("consoleTitle")}</footer>
    </div>
  );
}
