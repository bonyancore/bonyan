/**
 * Maps backend notification `link` strings to Expo Router app routes.
 * Returns `null` when the link is missing or does not map to a supported mobile route.
 */
export function resolveNotificationDeepLink(link: string | null | undefined): string | null {
  if (!link) return null;
  const trimmed = link.trim();
  if (!trimmed) return null;

  const prMatch = trimmed.match(/\/purchase-requests\/([0-9a-fA-F-]{36})/);
  if (prMatch) {
    return `/(app)/requests/${prMatch[1]}`;
  }

  const approvalMatch = trimmed.match(/\/approvals(?:\/instances)?\/([0-9a-fA-F-]{36})/);
  if (approvalMatch) {
    return `/(app)/approvals/${approvalMatch[1]}`;
  }

  const projectMatch = trimmed.match(/\/projects\/([0-9a-fA-F-]{36})/);
  if (projectMatch) {
    return `/(app)/projects/${projectMatch[1]}`;
  }

  return null;
}
