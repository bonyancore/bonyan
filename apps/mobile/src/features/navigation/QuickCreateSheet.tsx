import { useRouter } from 'expo-router';
import { useTranslation } from 'react-i18next';
import { View } from 'react-native';

import {
  BottomSheet,
  Icon,
  type IconName,
  ListRow,
  SolidSurface,
  Text,
} from '@/components/ui';
import { colors } from '@/design/tokens';
import { useValidatedFieldContext } from '@/features/context/queries';

import { canAnyPermission, useNavShellStore } from './shell-store';

type QuickCreateAction = {
  key: string;
  title: string;
  subtitle: string;
  icon: IconName;
  iconColor: string;
  route: string;
  visible: boolean;
};

export function QuickCreateSheet() {
  const { t } = useTranslation();
  const router = useRouter();
  const visible = useNavShellStore((s) => s.quickCreateOpen);
  const setVisible = useNavShellStore((s) => s.setQuickCreateOpen);
  const ctx = useValidatedFieldContext();
  const perms = ctx.effectivePermissions;

  const allActions: QuickCreateAction[] = [
    {
      key: 'daily-report',
      title: t('quickCreate.dailyReport'),
      subtitle: t('quickCreate.dailyReportSub'),
      icon: 'fileText',
      iconColor: colors.action,
      route: '/(app)/site-reports/new',
      visible: canAnyPermission(perms, [
        'planning.daily_report.create',
        'planning.daily_report.edit',
      ]),
    },
    {
      key: 'material-request',
      title: t('quickCreate.materialRequest'),
      subtitle: t('quickCreate.materialRequestSub'),
      icon: 'procurement',
      iconColor: colors.info,
      route: '/(app)/requests/new',
      visible: canAnyPermission(perms, [
        'planning.site_request.create',
        'procurement.pr.create',
        'procurement.purchase_request.create',
      ]),
    },
    {
      key: 'progress-update',
      title: t('quickCreate.progressUpdate'),
      subtitle: t('quickCreate.progressUpdateSub'),
      icon: 'camera',
      iconColor: colors.success,
      route: '/(app)/progress',
      visible: canAnyPermission(perms, [
        'planning.progress.create',
        'planning.progress.view',
      ]),
    },
    {
      key: 'inspection',
      title: t('quickCreate.inspectionCheck'),
      subtitle: t('quickCreate.inspectionCheckSub'),
      icon: 'checkCircle',
      iconColor: colors.warning,
      route: ctx.selectedWorkPackage
        ? `/(app)/inspections/${ctx.selectedWorkPackage.id}`
        : '/(app)/inspections/active',
      visible: canAnyPermission(perms, [
        'planning.progress.create',
        'planning.progress.view',
      ]),
    },
    {
      key: 'delivery-received',
      title: t('quickCreate.deliveryReceived'),
      subtitle: t('quickCreate.deliveryReceivedSub'),
      icon: 'truck',
      iconColor: colors.chartIris,
      route: '/(app)/deliveries/receive',
      visible: canAnyPermission(perms, [
        'procurement.grn.create',
        'procurement.goods_receipt.create',
      ]),
    },
  ];
  const actions = allActions.filter((a) => a.visible);

  return (
    <BottomSheet
      visible={visible}
      onClose={() => setVisible(false)}
      title={t('quickCreate.title')}
      footerNote={t('quickCreate.footerNote')}
    >
      {actions.length === 0 ? (
        <View className="py-4">
          <Text variant="footnote" tone="muted">
            {t('project.permissionRestricted')}
          </Text>
        </View>
      ) : (
        <SolidSurface style={{ overflow: 'hidden' }}>
          {actions.map((action, index) => (
            <View key={action.key}>
              {index > 0 ? <View className="h-px bg-line ms-14" /> : null}
              <ListRow
                leading={
                  <View className="h-9 w-9 items-center justify-center rounded-control bg-raised">
                    <Icon name={action.icon} size={18} color={action.iconColor} />
                  </View>
                }
                title={action.title}
                subtitle={action.subtitle}
                onPress={() => {
                  setVisible(false);
                  router.push(action.route as never);
                }}
              />
            </View>
          ))}
        </SolidSurface>
      )}
    </BottomSheet>
  );
}
