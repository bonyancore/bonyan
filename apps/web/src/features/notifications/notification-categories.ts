export interface NotificationCategoryConfig {
  code: string;
  labelKey: string;
  mandatory: boolean;
}

export const NOTIFICATION_CATEGORIES: readonly NotificationCategoryConfig[] = [
  { code: "approval", labelKey: "approval", mandatory: true },
  { code: "security", labelKey: "security", mandatory: true },
  { code: "procurement", labelKey: "procurement", mandatory: false },
  { code: "site", labelKey: "site", mandatory: false },
];

export const CHANNELS_WHATSAPP_ENABLED = false;

export function isMandatoryCategory(category: string): boolean {
  return NOTIFICATION_CATEGORIES.some((c) => c.code === category && c.mandatory);
}
