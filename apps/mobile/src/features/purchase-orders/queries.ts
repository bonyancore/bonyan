import { useQuery } from '@tanstack/react-query';

import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys } from '@/core/query/keys';

import { getPurchaseOrder, listPurchaseOrders } from './api';

export function usePurchaseOrdersQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.purchaseOrders.list(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => listPurchaseOrders(projectId!, undefined, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && projectId),
    staleTime: 30_000,
  });
}

export function usePurchaseOrderDetailQuery(id: string | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.purchaseOrders.detail(user?.tenantId, user?.id, id),
    queryFn: ({ signal }) => getPurchaseOrder(id!, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && id),
    staleTime: 30_000,
  });
}
