import type { CreateAction, ShellTab } from './tabs';
import { CREATE_ACTIONS, SHELL_TABS } from './tabs';

/**
 * The API serialises `EffectiveEntitlementStatus` as a number
 * (NotEnabled=0, Trial=1, Active=2, ReadOnly=3, Suspended=4), but the contract
 * type allows a string for forward compatibility. Accept both so a module is
 * never reported as disabled just because the wire format changed.
 */
const ENTITLED_STATUS_NAMES = ['Active', 'Trial', 'ReadOnly'] as const;
const ENTITLED_STATUS_CODES: readonly number[] = [2, 1, 3];

export function isModuleEnabled(effectiveStatus: string | number | null | undefined): boolean {
  if (effectiveStatus === null || effectiveStatus === undefined) return false;

  if (typeof effectiveStatus === 'number') {
    return ENTITLED_STATUS_CODES.includes(effectiveStatus);
  }

  const trimmed = effectiveStatus.trim();
  if (trimmed === '') return false;

  // Numeric strings are the common case: the API sends 2, not "Active".
  const asNumber = Number(trimmed);
  if (Number.isFinite(asNumber)) {
    return ENTITLED_STATUS_CODES.includes(asNumber);
  }

  return (ENTITLED_STATUS_NAMES as readonly string[]).includes(trimmed);
}

export function isModuleReadOnly(effectiveStatus: string | number | null | undefined): boolean {
  if (effectiveStatus === null || effectiveStatus === undefined) return false;
  if (typeof effectiveStatus === 'number') return effectiveStatus === 3;
  const trimmed = effectiveStatus.trim();
  if (trimmed === '') return false;
  const asNumber = Number(trimmed);
  if (Number.isFinite(asNumber)) return asNumber === 3;
  return trimmed === 'ReadOnly';
}

export function visibleTabs(permissions: readonly string[]): ShellTab[] {
  return SHELL_TABS.filter((tab) => !tab.permission || permissions.includes(tab.permission));
}

export function visibleCreateActions(
  permissions: readonly string[],
  moduleEnabled: (moduleCode: string) => boolean,
): CreateAction[] {
  return CREATE_ACTIONS.filter(
    (action) => permissions.includes(action.permission) && moduleEnabled(action.moduleCode),
  );
}
