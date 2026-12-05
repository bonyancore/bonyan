import type { Metadata } from "next";
import type { ReactNode } from "react";
import { getLocale, setRequestLocale } from "next-intl/server";
import type { Locale } from "@/i18n/locales";
import { getMarketingContent } from "@/content/marketing";
import { MarketingProvider } from "@/components/marketing/scene/MarketingContext";
import { SceneCanvas } from "@/components/marketing/scene/SceneCanvas";
import { MarketingHeader } from "@/components/marketing/MarketingHeader";
import { DemoDialog } from "@/components/marketing/DemoDialog";
import "./marketing.css";

const siteUrl = process.env.NEXT_PUBLIC_SITE_URL || "http://localhost:3000";

export async function generateMetadata(): Promise<Metadata> {
  const locale = (await getLocale()) as Locale;
  const content = getMarketingContent(locale);

  return {
    metadataBase: new URL(siteUrl),
    title: content.meta.title,
    description: content.meta.description,
    alternates: {
      canonical: `/${locale}`,
      languages: {
        ar: "/ar",
        en: "/en",
        "x-default": "/ar",
      },
    },
    openGraph: {
      title: content.meta.title,
      description: content.meta.description,
      url: `/${locale}`,
      siteName: content.meta.brand,
      type: "website",
      locale: locale === "ar" ? "ar_EG" : "en_US",
      alternateLocale: locale === "ar" ? ["en_US"] : ["ar_EG"],
      images: [
        {
          url: `/og-${locale}.png`,
          width: 1200,
          height: 630,
          alt: content.meta.title,
        },
      ],
    },
    twitter: {
      card: "summary_large_image",
      title: content.meta.title,
      description: content.meta.description,
      images: [`/og-${locale}.png`],
    },
  };
}

export default async function MarketingLayout({
  children,
}: {
  children: ReactNode;
}) {
  const locale = (await getLocale()) as Locale;
  setRequestLocale(locale);
  const content = getMarketingContent(locale);

  return (
    <div className="bonyan-mk">
      <a className="skip-link" href="#top">
        {content.meta.skipToContent}
      </a>
      <MarketingProvider stageCount={content.loop.stages.length}>
        <SceneCanvas stageCount={content.loop.stages.length} />
        <MarketingHeader locale={locale} content={content} />
        {children}
        <DemoDialog content={content} />
      </MarketingProvider>
    </div>
  );
}
