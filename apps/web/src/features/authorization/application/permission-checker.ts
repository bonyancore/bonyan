export function hasPermission(
  permissions: readonly string[] | null | undefined,
  required: string,
): boolean {
  if (!permissions || permissions.length === 0) {
    return false;
  }
  return permissions.includes("*") || permissions.includes(required);
}

export function hasAnyPermission(
  permissions: readonly string[] | null | undefined,
  required: readonly string[],
): boolean {
  if (!permissions || permissions.length === 0) {
    return false;
  }
  if (permissions.includes("*")) {
    return true;
  }
  return required.some((perm) => permissions.includes(perm));
}
