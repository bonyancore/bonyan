import type { CreateAction, ShellTab } from './tabs';
import { CREATE_ACTIONS, SHELL_TABS } from './tabs';

const ENTITLED_STATUSES = ['Active', 'Trial', 'ReadOnly'] as const;

export function isModuleEnabled(effectiveStatus: string | null | undefined): boolean {
  if (!effectiveStatus) return false;
  return (ENTITLED_STATUSES as readonly string[]).includes(effectiveStatus);
}

export function isModuleReadOnly(effectiveStatus: string | null | undefined): boolean {
  return effectiveStatus === 'ReadOnly';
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
