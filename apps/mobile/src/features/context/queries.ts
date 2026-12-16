import { useInfiniteQuery, useQuery } from '@tanstack/react-query';
import { useEffect, useMemo } from 'react';

import { ApiError } from '@/core/api/client';
import { useAuthStore } from '@/core/auth/session-store';
import { queryKeys, type ProjectListFilters, type WorkPackageListFilters } from '@/core/query/keys';
import { hasPermission, useMyPermissionsQuery } from '@/features/auth/queries';

import {
  fetchCostCodeTree,
  fetchProjectDetail,
  fetchProjectsPage,
  fetchProjectZones,
  fetchUnits,
  fetchWorkPackagesPage,
} from './api';
import { useFieldContextStore } from './store';

const REFERENCE_STALE_TIME_MS = 5 * 60 * 1000;

export function useProjectsQuery(filters: ProjectListFilters = {}, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useInfiniteQuery({
    queryKey: queryKeys.projects.list(user?.tenantId, user?.id, filters),
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) =>
      fetchProjectsPage({ ...filters, cursor: pageParam, limit: 50 }, signal),
    getNextPageParam: (lastPage) => lastPage.nextCursor ?? undefined,
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId && user?.id),
    staleTime: 60 * 1000,
  });
}

export function useProjectDetailQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.projects.detail(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => fetchProjectDetail(projectId!, signal),
    enabled:
      enabled &&
      status === 'authenticated' &&
      Boolean(user?.tenantId && user?.id && projectId),
    staleTime: 60 * 1000,
  });
}

export function useProjectZonesQuery(projectId: string | null | undefined, enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.projects.zones(user?.tenantId, user?.id, projectId),
    queryFn: ({ signal }) => fetchProjectZones(projectId!, signal),
    enabled:
      enabled &&
      status === 'authenticated' &&
      Boolean(user?.tenantId && user?.id && projectId),
    staleTime: REFERENCE_STALE_TIME_MS,
  });
}

export function useWorkPackagesQuery(
  projectId: string | null | undefined,
  filters: WorkPackageListFilters = {},
  enabled = true,
) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useInfiniteQuery({
    queryKey: queryKeys.workPackages.list(user?.tenantId, user?.id, projectId, filters),
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) =>
      fetchWorkPackagesPage(
        {
          projectId: projectId!,
          ...filters,
          cursor: pageParam,
          limit: 50,
        },
        signal,
      ),
    getNextPageParam: (lastPage) => lastPage.nextCursor ?? undefined,
    enabled:
      enabled &&
      status === 'authenticated' &&
      Boolean(user?.tenantId && user?.id && projectId),
    staleTime: 60 * 1000,
  });
}

export function useUnitsQuery(enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.units.list(user?.tenantId, { isActive: true }),
    queryFn: ({ signal }) => fetchUnits({ isActive: true }, signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId),
    staleTime: REFERENCE_STALE_TIME_MS,
  });
}

export function useCostCodeTreeQuery(enabled = true) {
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);

  return useQuery({
    queryKey: queryKeys.costCodes.tree(user?.tenantId),
    queryFn: ({ signal }) => fetchCostCodeTree(signal),
    enabled: enabled && status === 'authenticated' && Boolean(user?.tenantId),
    staleTime: REFERENCE_STALE_TIME_MS,
  });
}

/**
 * Orchestrates authenticated field context: projects, active project membership revalidation,
 * zones, work packages, units, and cost codes gated by effective permissions.
 */
export function useValidatedFieldContext(overrideProjectId?: string | null) {
  const user = useAuthStore((s) => s.user);
  const storedProjectId = useFieldContextStore((s) => s.selectedProjectId);
  const selectedZoneId = useFieldContextStore((s) => s.selectedZoneId);
  const selectedWorkPackageId = useFieldContextStore((s) => s.selectedWorkPackageId);
  const revalidateProjectAccess = useFieldContextStore((s) => s.revalidateProjectAccess);
  const invalidateUnauthorizedProject = useFieldContextStore(
    (s) => s.invalidateUnauthorizedProject,
  );
  const revalidateZones = useFieldContextStore((s) => s.revalidateZones);
  const revalidateWorkPackages = useFieldContextStore((s) => s.revalidateWorkPackages);

  const activeProjectId = overrideProjectId !== undefined ? overrideProjectId : storedProjectId;

  const permissionsQuery = useMyPermissionsQuery(activeProjectId);
  const effectivePermissions =
    permissionsQuery.data?.permissions ?? user?.permissions ?? undefined;

  const canViewProjects =
    effectivePermissions === undefined || hasPermission(effectivePermissions, 'core.project.view');
  const canViewZones =
    effectivePermissions === undefined || hasPermission(effectivePermissions, 'core.zone.view');
  const canViewWorkPackages =
    effectivePermissions === undefined ||
    hasPermission(effectivePermissions, 'core.work_package.view');
  const canViewUnits =
    effectivePermissions === undefined || hasPermission(effectivePermissions, 'core.unit.view');
  const canViewCostCodes =
    effectivePermissions === undefined ||
    hasPermission(effectivePermissions, 'core.cost_code.view');

  const projectsQuery = useProjectsQuery({}, canViewProjects);
  const projects = useMemo(
    () => projectsQuery.data?.pages.flatMap((page) => page.items) ?? [],
    [projectsQuery.data],
  );

  const projectDetailQuery = useProjectDetailQuery(activeProjectId, canViewProjects);
  const zonesQuery = useProjectZonesQuery(activeProjectId, canViewZones);
  const workPackagesQuery = useWorkPackagesQuery(activeProjectId, {}, canViewWorkPackages);
  const unitsQuery = useUnitsQuery(canViewUnits);
  const costCodesQuery = useCostCodeTreeQuery(canViewCostCodes);

  const zones = useMemo(() => zonesQuery.data ?? [], [zonesQuery.data]);
  const workPackages = useMemo(
    () => workPackagesQuery.data?.pages.flatMap((page) => page.items) ?? [],
    [workPackagesQuery.data],
  );

  // Revalidate persisted project membership against backend when all project pages are loaded
  useEffect(() => {
    if (
      overrideProjectId === undefined &&
      projectsQuery.isSuccess &&
      !projectsQuery.hasNextPage
    ) {
      revalidateProjectAccess(projects.map((p) => p.id));
    }
  }, [
    overrideProjectId,
    projectsQuery.isSuccess,
    projectsQuery.hasNextPage,
    projects,
    revalidateProjectAccess,
  ]);

  // Also immediately revoke if GET /projects/{id} or /me/permissions?projectId returns 403/404
  useEffect(() => {
    if (!activeProjectId || overrideProjectId !== undefined) return;
    const detailErr = projectDetailQuery.error;
    const permErr = permissionsQuery.error;
    const isDenied = (err: unknown) =>
      err instanceof ApiError && (err.status === 403 || err.status === 404);
    if (isDenied(detailErr) || isDenied(permErr)) {
      invalidateUnauthorizedProject(activeProjectId);
    }
  }, [
    activeProjectId,
    overrideProjectId,
    projectDetailQuery.error,
    permissionsQuery.error,
    invalidateUnauthorizedProject,
  ]);

  // Revalidate persisted zone & work package selections against live server lists
  useEffect(() => {
    if (activeProjectId && zonesQuery.isSuccess) {
      revalidateZones(activeProjectId, zones);
    }
  }, [activeProjectId, zonesQuery.isSuccess, zones, revalidateZones]);

  useEffect(() => {
    if (
      activeProjectId &&
      workPackagesQuery.isSuccess &&
      !workPackagesQuery.hasNextPage
    ) {
      revalidateWorkPackages(activeProjectId, workPackages);
    }
  }, [
    activeProjectId,
    workPackagesQuery.isSuccess,
    workPackagesQuery.hasNextPage,
    workPackages,
    revalidateWorkPackages,
  ]);

  const selectedProject =
    projectDetailQuery.data ?? projects.find((p) => p.id === activeProjectId) ?? null;
  const selectedZone = zones.find((z) => z.id === selectedZoneId) ?? null;
  const selectedWorkPackage =
    workPackages.find((wp) => wp.id === selectedWorkPackageId) ?? null;

  return {
    user,
    permissions: effectivePermissions,
    effectivePermissions,
    permissionsQuery,
    canViewProjects,
    canViewZones,
    canViewWorkPackages,
    canViewUnits,
    canViewCostCodes,
    projects,
    projectsQuery,
    activeProjectId,
    selectedProject,
    projectDetailQuery,
    zones,
    zonesQuery,
    selectedZone,
    workPackages,
    workPackagesQuery,
    selectedWorkPackage,
    unitsQuery,
    costCodesQuery,
  };
}
