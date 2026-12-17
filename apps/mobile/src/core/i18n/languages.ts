export const languages = {
  ar: { label: 'العربية', direction: 'rtl' },
  en: { label: 'English', direction: 'ltr' },
} as const;

export type Language = keyof typeof languages;

export const languageCodes = Object.keys(languages) as Language[];

export const defaultLanguage: Language = 'ar';

export const isLanguage = (value: string | null | undefined): value is Language =>
  value !== null && value !== undefined && value in languages;
