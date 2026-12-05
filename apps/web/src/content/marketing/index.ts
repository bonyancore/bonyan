import type { Locale } from "@/i18n/locales";
import { marketingAr } from "./ar";
import { marketingEn } from "./en";
import type { MarketingContent } from "./types";

export function getMarketingContent(locale: Locale): MarketingContent {
  return locale === "ar" ? marketingAr : marketingEn;
}

export type { MarketingContent };
