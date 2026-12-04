import { getLocale } from "next-intl/server";
import type { Locale } from "@/i18n/locales";
import { getLandingContent } from "@/content";
import { Compare } from "@/components/landing/Compare";
import { FinalCta } from "@/components/landing/FinalCta";
import { HeroRoom } from "@/components/landing/hero/HeroRoom";
import { InteractiveChainPair } from "@/components/landing/InteractiveChainPair";
import { ProcurementDemo } from "@/components/landing/ProcurementDemo";
import { Roles } from "@/components/landing/Roles";
import { SavingsCalculator } from "@/components/landing/SavingsCalculator";
import { Schedule } from "@/components/landing/Schedule";
import { ScrollChoreography } from "@/components/landing/ScrollChoreography";

export default async function LandingPage() {
  const locale = (await getLocale()) as Locale;
  const content = getLandingContent(locale);

  return (
    <>
      <ScrollChoreography />
      <HeroRoom locale={locale} content={content.hero} />
      <InteractiveChainPair leaks={content.leaks} hub={content.hub} />
      <ProcurementDemo content={content.procurement} />
      <SavingsCalculator content={content.savings} />
      <Compare content={content.compare} />
      <Roles content={content.roles} />
      <Schedule content={content.schedule} />
      <FinalCta content={content.cta} brand={content.nav.brand} />
    </>
  );
}
