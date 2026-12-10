export function getSafeNotificationLink(link: string | null | undefined): string | null {
  if (!link) {
    return null;
  }
  const trimmed = link.trim();
  if (!trimmed.startsWith("/") || trimmed.startsWith("//")) {
    return null;
  }
  if (/[\r\n]/.test(trimmed) || trimmed.includes("\\")) {
    return null;
  }
  const stripped = trimmed.replace(/^\/(ar|en)(?=\/|$)/, "");
  return stripped || "/";
}
