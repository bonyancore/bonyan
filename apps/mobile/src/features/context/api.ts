import type {
  CostCodeSummary,
  ProjectDetail,
  ProjectPage,
  UnitSummary,
  WorkPackagePage,
  ZoneSummary,
} from '@/core/api/contracts';
import { openapiRequest } from '@/core/api/openapi';

export interface ListProjectsParams {
  status?: string;
  projectType?: string;
  q?: string;
  cursor?: string;
  limit?: number;
}

export interface ListWorkPackagesParams {
  projectId: string;
  status?: string;
  tradeId?: string;
  cursor?: string;
  limit?: number;
}

export async function fetchProjectsPage(
  params: ListProjectsParams = {},
  signal?: AbortSignal,
): Promise<ProjectPage> {
  const { data } = await openapiRequest('/api/v1/core/projects', 'get', {
    query: {
      status: params.status,
      projectType: params.projectType,
      q: params.q,
      cursor: params.cursor,
      limit: params.limit ?? 50,
    },
    signal,
  });
  return data;
}

export async function fetchProjectDetail(
  projectId: string,
  signal?: AbortSignal,
): Promise<ProjectDetail> {
  const { data } = await openapiRequest<'/api/v1/core/projects/{id}', 'get', ProjectDetail>(
    '/api/v1/core/projects/{id}',
    'get',
    {
      pathParams: { id: projectId },
      signal,
    },
  );
  return data;
}

export async function fetchProjectZones(
  projectId: string,
  signal?: AbortSignal,
): Promise<ZoneSummary[]> {
  const { data } = await openapiRequest<'/api/v1/core/projects/{id}/zones', 'get', ZoneSummary[]>(
    '/api/v1/core/projects/{id}/zones',
    'get',
    {
      pathParams: { id: projectId },
      signal,
    },
  );
  return data;
}

export async function fetchWorkPackagesPage(
  params: ListWorkPackagesParams,
  signal?: AbortSignal,
): Promise<WorkPackagePage> {
  const { data } = await openapiRequest('/api/v1/core/work-packages', 'get', {
    query: {
      projectId: params.projectId,
      status: params.status,
      tradeId: params.tradeId,
      cursor: params.cursor,
      limit: params.limit ?? 50,
    },
    signal,
  });
  return data;
}

export async function fetchUnits(
  params: { dimension?: string; isActive?: boolean } = {},
  signal?: AbortSignal,
): Promise<UnitSummary[]> {
  const { data } = await openapiRequest<'/api/v1/core/units', 'get', UnitSummary[]>(
    '/api/v1/core/units',
    'get',
    {
      query: params,
      signal,
    },
  );
  return data;
}

export async function fetchCostCodeTree(signal?: AbortSignal): Promise<CostCodeSummary[]> {
  const { data } = await openapiRequest<'/api/v1/core/cost-codes/tree', 'get', CostCodeSummary[]>(
    '/api/v1/core/cost-codes/tree',
    'get',
    { signal },
  );
  return data;
}

export async function fetchCostCodes(
  params: { parentId?: string; isActive?: boolean } = {},
  signal?: AbortSignal,
): Promise<CostCodeSummary[]> {
  const { data } = await openapiRequest<'/api/v1/core/cost-codes', 'get', CostCodeSummary[]>(
    '/api/v1/core/cost-codes',
    'get',
    {
      query: params,
      signal,
    },
  );
  return data;
}
