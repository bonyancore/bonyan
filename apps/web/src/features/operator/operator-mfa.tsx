"use client";

import { useState, type FormEvent } from "react";
import { useTranslations } from "next-intl";
import { Check, Copy, ShieldCheck } from "lucide-react";
import { Button, buttonVariants } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { Link } from "@/i18n/navigation";
import { resolveErrorKey } from "@/lib/api/errors";
import {
  activateOperatorMfa,
  enrollOperatorMfa,
  type OperatorMfaEnrollResponse,
} from "./api";

export function OperatorMfa() {
  const t = useTranslations("operator");
  const tErrors = useTranslations("errors");

  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [enrollment, setEnrollment] = useState<OperatorMfaEnrollResponse | null>(null);
  const [code, setCode] = useState("");
  const [copied, setCopied] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [activated, setActivated] = useState(false);

  const copySecret = async () => {
    if (!enrollment) return;
    await navigator.clipboard.writeText(enrollment.secretBase32);
    setCopied(true);
    setTimeout(() => setCopied(false), 2000);
  };

  const submitEnrollment = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);
    setSubmitting(true);
    try {
      const response = await enrollOperatorMfa({
        email: email.trim(),
        password,
      });
      setEnrollment(response);
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    } finally {
      setSubmitting(false);
    }
  };

  const submitActivation = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setError(null);
    setSubmitting(true);
    try {
      await activateOperatorMfa({
        email: email.trim(),
        password,
        totpCode: code.trim(),
      });
      setEnrollment(null);
      setCode("");
      setPassword("");
      setActivated(true);
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="bg-blueprint flex min-h-screen flex-col justify-between px-6 py-8">
      <header className="mx-auto flex w-full max-w-md items-center gap-2 font-semibold text-foreground">
        <ShieldCheck className="size-5 text-primary" aria-hidden />
        <span>{t("consoleTitle")}</span>
      </header>

      <main className="mx-auto w-full max-w-md py-8">
        <Card className="space-y-5 p-6">
          <div className="space-y-1">
            <h1 className="text-h2 text-foreground">{t("mfaTitle")}</h1>
            <p className="text-caption text-muted-foreground">
              {activated ? t("mfaActivatedHint") : t("mfaSubtitle")}
            </p>
          </div>

          {error ? <InfoBanner tone="danger">{error}</InfoBanner> : null}

          {activated ? (
            <div className="space-y-4">
              <InfoBanner tone="ok">{t("mfaActivated")}</InfoBanner>
              <Link href="/operator/login" className={buttonVariants()}>
                {t("backToLogin")}
              </Link>
            </div>
          ) : !enrollment ? (
            <form onSubmit={submitEnrollment} className="space-y-4">
              <Field id="mfa-email" label={t("emailLabel")} required>
                <Input
                  id="mfa-email"
                  type="email"
                  autoComplete="username"
                  value={email}
                  onChange={(event) => setEmail(event.target.value)}
                  required
                />
              </Field>
              <Field id="mfa-password" label={t("passwordLabel")} required>
                <Input
                  id="mfa-password"
                  type="password"
                  autoComplete="current-password"
                  value={password}
                  onChange={(event) => setPassword(event.target.value)}
                  required
                />
              </Field>
              <div className="flex items-center justify-between gap-2">
                <Link href="/operator/login" className={buttonVariants({ variant: "ghost" })}>
                  {t("backToLogin")}
                </Link>
                <Button type="submit" disabled={submitting}>
                  {t("enrollButton")}
                </Button>
              </div>
            </form>
          ) : (
            <form onSubmit={submitActivation} className="space-y-4">
              <p className="text-caption text-muted-foreground">{t("enrollStep2")}</p>
              <div className="space-y-3 rounded-md border border-border bg-sand-100/70 p-3">
                <div>
                  <div className="text-overline text-ink-600">{t("secretLabel")}</div>
                  <div className="flex items-center justify-between gap-2">
                    <code className="num break-all text-caption font-semibold text-foreground" dir="ltr">
                      {enrollment.secretBase32}
                    </code>
                    <Button size="sm" variant="outline" onClick={copySecret}>
                      {copied ? <Check className="size-3.5" aria-hidden /> : <Copy className="size-3.5" aria-hidden />}
                      <span>{copied ? t("copied") : t("copySecret")}</span>
                    </Button>
                  </div>
                </div>
                <div>
                  <div className="text-overline text-ink-600">{t("otpUriLabel")}</div>
                  <code className="block break-all text-micro text-muted-foreground" dir="ltr">
                    {enrollment.otpAuthUri}
                  </code>
                </div>
              </div>
              <Field id="mfa-code" label={t("totpLabel")} required>
                <Input
                  id="mfa-code"
                  inputMode="numeric"
                  autoComplete="one-time-code"
                  maxLength={6}
                  className="num tracking-widest"
                  dir="ltr"
                  value={code}
                  onChange={(event) => setCode(event.target.value.replace(/\D/g, "").slice(0, 6))}
                  required
                />
              </Field>
              <div className="flex items-center justify-between gap-2">
                <Button
                  variant="ghost"
                  onClick={() => {
                    setEnrollment(null);
                    setError(null);
                  }}
                >
                  {t("backToLogin")}
                </Button>
                <Button type="submit" disabled={submitting || code.length !== 6}>
                  {t("activateButton")}
                </Button>
              </div>
            </form>
          )}
        </Card>
      </main>

      <footer className="text-center text-micro text-muted-foreground">© {t("consoleTitle")}</footer>
    </div>
  );
}
