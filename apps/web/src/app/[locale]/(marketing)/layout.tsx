import type { Metadata } from "next";
import type { ReactNode } from "react";
import { getLocale } from "next-intl/server";
import type { Locale } from "@/i18n/locales";
import { getLandingContent } from "@/content";
import { MarketingHeader } from "@/components/landing/MarketingHeader";
import "./landing.css";

export async function generateMetadata(): Promise<Metadata> {
  const locale = (await getLocale()) as Locale;
  const content = getLandingContent(locale);
  return {
    title: content.meta.title,
    description: content.meta.description,
    alternates: {
      languages: {
        en: "/en",
        ar: "/ar",
      },
    },
    openGraph: {
      title: content.meta.title,
      description: content.meta.description,
      type: "website",
      locale: locale === "ar" ? "ar_EG" : "en_US",
    },
  };
}

export default async function MarketingLayout({
  children,
}: {
  children: ReactNode;
}) {
  const locale = (await getLocale()) as Locale;
  const content = getLandingContent(locale);

  return (
    <div className="cc-landing">
      <MarketingHeader locale={locale} content={content.nav} />
      <main>{children}</main>
    </div>
  );
}
