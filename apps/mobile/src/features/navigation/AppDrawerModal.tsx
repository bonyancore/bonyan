import { usePathname, useRouter } from 'expo-router';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';

import { type DrawerNavItem, NavigationDrawer } from '@/components/ui';
import { useAuthStore } from '@/core/auth/session-store';
import { changeLanguage } from '@/core/i18n';
import { useOfflineOutboxStore } from '@/core/offline/outbox';
import { usePreferences } from '@/core/preferences/store';
import { useOnlineStatus } from '@/core/query/online';
import { getInitials, getUserDisplayName } from '@/features/context/model';
import { useValidatedFieldContext } from '@/features/context/queries';

import { canAnyPermission, useNavShellStore } from './shell-store';

export function AppDrawerModal() {
  const { t } = useTranslation();
  const router = useRouter();
  const pathname = usePathname();
  const language = usePreferences((s) => s.language);
  const isOnline = useOnlineStatus();
  const user = useAuthStore((s) => s.user);
  const flushForOwner = useOfflineOutboxStore((s) => s.flushForOwner);

  const visible = useNavShellStore((s) => s.drawerOpen);
  const setVisible = useNavShellStore((s) => s.setDrawerOpen);

  const ctx = useValidatedFieldContext();
  const perms = ctx.effectivePermissions;

  // Automatically flush queued offline operations when connectivity is online
  useEffect(() => {
    if (isOnline && user?.tenantId && user?.id) {
      void flushForOwner(user.tenantId, user.id);
    }
  }, [isOnline, user?.tenantId, user?.id, flushForOwner]);

  const userName = getUserDisplayName(user, language) || t('app.name');
  const userRole =
    user?.jobTitle?.trim() ||
    ctx.permissionsQuery.data?.roles?.[0] ||
    user?.roles?.[0] ||
    t('context.companyWorkspace');
  const userAvatar = getInitials(userName);

  const entries: (DrawerNavItem & { route: string; show: boolean })[] = [
    {
      key: 'home',
      label: t('nav.home'),
      icon: 'home',
      route: '/(app)/(tabs)',
      show: true,
    },
    {
      key: 'projects',
      label: t('nav.projects'),
      icon: 'projects',
      route: '/(app)/(tabs)/projects',
      show: canAnyPermission(perms, ['core.project.view', 'core.project.read']),
    },
    {
      key: 'tasks',
      label: t('nav.tasks'),
      icon: 'tasks',
      route: '/(app)/(tabs)/tasks',
      show: canAnyPermission(perms, [
        'planning.schedule.view',
        'planning.progress.view',
        'planning.site_request.view',
      ]),
    },
    {
      key: 'approvals',
      label: t('nav.approvals'),
      icon: 'approvals',
      route: '/(app)/(tabs)/approvals',
      show: true,
    },
    {
      key: 'requests',
      label: t('procurement.requestsListTitle'),
      icon: 'procurement',
      route: '/(app)/requests',
      show: canAnyPermission(perms, [
        'planning.site_request.view',
        'procurement.pr.view',
        'procurement.pr.read',
      ]),
    },
    {
      key: 'purchase-orders',
      label: t('nav.purchaseOrders'),
      icon: 'truck',
      route: '/(app)/purchase-orders',
      show: canAnyPermission(perms, [
        'procurement.po.view',
        'procurement.po.read',
        'procurement.grn.view',
      ]),
    },
    {
      key: 'site-reports',
      label: t('nav.dailyReports'),
      icon: 'fileText',
      route: '/(app)/site-reports',
      show: canAnyPermission(perms, [
        'planning.daily_report.view',
        'planning.daily_report.create',
      ]),
    },
    {
      key: 'finance',
      label: t('nav.finance'),
      icon: 'finance',
      route: '/(app)/cash',
      show: canAnyPermission(perms, [
        'cash.forecast.view',
        'cash.payable.view',
        'cash.receivable.view',
        'cost.ledger.view',
      ]),
    },
    {
      key: 'sync',
      label: t('nav.sync'),
      icon: 'refresh',
      route: '/(app)/sync',
      show: true,
    },
  ];

  const visibleEntries = entries.filter((e) => e.show);

  const activeKey = pathname.includes('/purchase-orders')
    ? 'purchase-orders'
    : pathname.includes('/site-reports')
      ? 'site-reports'
      : pathname.includes('/cash') || pathname.includes('/certificates')
        ? 'finance'
        : pathname.includes('/sync')
          ? 'sync'
          : pathname.includes('/requests')
            ? 'requests'
            : pathname.includes('/approvals')
              ? 'approvals'
              : pathname.includes('/tasks')
                ? 'tasks'
                : pathname.includes('/projects')
                  ? 'projects'
                  : 'home';

  return (
    <NavigationDrawer
      visible={visible}
      onClose={() => setVisible(false)}
      userName={userName}
      userRole={userRole}
      userAvatar={userAvatar}
      items={visibleEntries}
      activeKey={activeKey}
      onSelect={(key) => {
        const target = visibleEntries.find((e) => e.key === key);
        if (target) {
          router.push(target.route as never);
        }
      }}
      currentLanguage={language}
      onLanguageToggle={() => {
        setVisible(false);
        void changeLanguage(language === 'ar' ? 'en' : 'ar');
      }}
      onSettingsPress={() => {
        setVisible(false);
        router.push('/(app)/(tabs)/settings');
      }}
    />
  );
}
