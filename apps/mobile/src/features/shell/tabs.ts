import type { IconName } from '@/components/ui';
import type { Resources } from '@/core/i18n/locales/en';

type Join<K extends string, P extends string> = `${K}.${P}`;

type LeafPaths<T> = T extends string
  ? never
  : {
      [K in keyof T & string]: T[K] extends string ? K : Join<K, LeafPaths<T[K]>>;
    }[keyof T & string];

export type TranslationKey = LeafPaths<Resources>;

export type ShellTab = {
  key: string;
  route: string;
  labelKey: TranslationKey;
  icon: IconName;
  permission?: string;
};

export const SHELL_TABS: readonly ShellTab[] = [
  { key: 'home', route: '/(app)/(tabs)', labelKey: 'nav.home', icon: 'home' },
  {
    key: 'projects',
    route: '/(app)/(tabs)/projects',
    labelKey: 'nav.projects',
    icon: 'projects',
  },
];

export type CreateAction = {
  key: string;
  labelKey: TranslationKey;
  icon: IconName;
  route: string;
  permission: string;
  moduleCode: string;
};

export const CREATE_ACTIONS: readonly CreateAction[] = [
  {
    key: 'material-request',
    labelKey: 'create.materialRequest',
    icon: 'procurement',
    route: '/(app)/requests/new',
    permission: 'planning.site_request.create',
    moduleCode: 'planning',
  },
];
