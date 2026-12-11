import { QueryClient } from '@tanstack/react-query';

import { ApiError, NetworkError } from '@/core/api/client';

const minute = 60 * 1000;

function shouldRetryQuery(failureCount: number, error: unknown): boolean {
  if (error instanceof NetworkError && error.isCancelled) {
    return false;
  }
  if (error instanceof ApiError) {
    if (error.status === 401 || error.status === 403 || error.status === 404 || error.status === 400) {
      return false;
    }
  }
  return failureCount < 2;
}

export const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      networkMode: 'offlineFirst',
      staleTime: minute,
      gcTime: 24 * 60 * minute,
      retry: shouldRetryQuery,
    },
    mutations: {
      networkMode: 'offlineFirst',
      retry: false,
    },
  },
});
