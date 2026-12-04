import type { Locale } from "@/i18n/locales";
import { landingAr } from "./landing.ar";
import { landingEn } from "./landing.en";
import type { LandingContent } from "./landing.types";

export function getLandingContent(locale: Locale): LandingContent {
  return locale === "ar" ? landingAr : landingEn;
}

export function formatLocaleDigits(value: string | number, locale: Locale): string {
  const str = String(value);
  if (locale !== "ar") return str;
  const arabicDigits = ["٠", "١", "٢", "٣", "٤", "٥", "٦", "٧", "٨", "٩"];
  return str.replace(/\d/g, (d) => arabicDigits[Number(d)] ?? d);
}

export function formatNumber(n: number): string {
  return new Intl.NumberFormat("en-US").format(Math.round(n));
}
