export function getFormattingLocale(locale: string, numerals?: string | null): string {
  if (locale === "ar") {
    if (numerals === "arabic" || numerals === "eastern") {
      return "ar-EG-u-nu-arab";
    }
    return "ar-EG-u-nu-latn";
  }
  return "en-US";
}

export function formatNumber(
  value: number,
  options?: {
    locale?: string;
    numerals?: string | null;
    maximumFractionDigits?: number;
  },
): string {
  const fmtLocale = getFormattingLocale(options?.locale ?? "ar", options?.numerals);
  return new Intl.NumberFormat(fmtLocale, {
    maximumFractionDigits: options?.maximumFractionDigits ?? 0,
  }).format(value);
}

export function formatCurrency(
  value: number,
  currency: string,
  options?: {
    locale?: string;
    numerals?: string | null;
  },
): string {
  const formatted = formatNumber(value, {
    locale: options?.locale,
    numerals: options?.numerals,
    maximumFractionDigits: 2,
  });
  return currency ? `${formatted} ${currency}` : formatted;
}

export function formatDateValue(
  value: string | Date,
  options?: {
    locale?: string;
    numerals?: string | null;
    dateStyle?: "short" | "medium" | "long";
  },
): string {
  const date = typeof value === "string" ? new Date(value) : value;
  if (Number.isNaN(date.getTime())) {
    return typeof value === "string" ? value : "";
  }
  const fmtLocale = getFormattingLocale(options?.locale ?? "ar", options?.numerals);
  return new Intl.DateTimeFormat(fmtLocale, {
    dateStyle: options?.dateStyle ?? "medium",
  }).format(date);
}
