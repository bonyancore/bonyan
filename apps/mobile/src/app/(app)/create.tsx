import { Redirect } from 'expo-router';

import { useEntitlement, usePermissions } from '@/features/auth/usePermissions';

export default function CreateRoute() {
  const permissions = usePermissions();
  const planning = useEntitlement('planning');

  if (permissions.isLoading || planning.isLoading) {
    return null;
  }

  if (!permissions.has('planning.site_request.create') || !planning.isEnabled) {
    return <Redirect href="/(app)/(tabs)" />;
  }

  return <Redirect href="/(app)/requests/new" />;
}
