import { getLocale, setRequestLocale } from "next-intl/server";
import type { Locale } from "@/i18n/locales";
import { getMarketingContent } from "@/content/marketing";
import { HeroSection } from "@/components/marketing/HeroSection";
import { AudienceSection } from "@/components/marketing/AudienceSection";
import { ProblemSection } from "@/components/marketing/ProblemSection";
import { SystemSection } from "@/components/marketing/SystemSection";
import { LoopSection } from "@/components/marketing/LoopSection";
import { ProductSection } from "@/components/marketing/ProductSection";
import { IntelligenceSection } from "@/components/marketing/IntelligenceSection";
import { RolesSection } from "@/components/marketing/RolesSection";
import { DifferenceSection } from "@/components/marketing/DifferenceSection";
import { StatusSection } from "@/components/marketing/StatusSection";
import { NextSection } from "@/components/marketing/NextSection";
import { FinalSection } from "@/components/marketing/FinalSection";

export default async function MarketingPage() {
  const locale = (await getLocale()) as Locale;
  setRequestLocale(locale);
  const content = getMarketingContent(locale);

  const jsonLd = {
    "@context": "https://schema.org",
    "@type": "SoftwareApplication",
    name: content.meta.brand,
    applicationCategory: "BusinessApplication",
    operatingSystem: "Web",
    inLanguage: ["ar", "en"],
    description: content.meta.description,
  };

  return (
    <main id="top">
      <script
        type="application/ld+json"
        dangerouslySetInnerHTML={{ __html: JSON.stringify(jsonLd) }}
      />
      <HeroSection content={content.hero} />
      <AudienceSection content={content.audience} />
      <ProblemSection content={content.problem} />
      <SystemSection content={content.system} statusLabels={content.statusLabels} />
      <LoopSection content={content.loop} statusLabels={content.statusLabels} />
      <ProductSection content={content.product} />
      <IntelligenceSection content={content.intelligence} />
      <RolesSection content={content.roles} />
      <DifferenceSection
        content={content.difference}
        brand={content.meta.brand}
        statusLabels={content.statusLabels}
      />
      <StatusSection content={content.status} statusLabels={content.statusLabels} />
      <NextSection content={content.next} />
      <FinalSection
        content={content.final}
        nav={content.nav}
        brand={content.meta.brand}
      />
    </main>
  );
}
