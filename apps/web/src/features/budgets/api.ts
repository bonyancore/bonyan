import { apiRequest } from "@/lib/api/client";
import { openapiRequest } from "@/lib/api/openapi";

export interface BudgetSummary {
  id: string;
  projectId: string;
  number: string | null;
  version: number;
  supersedesId: string | null;
  changeReason: string | null;
  status: string;
  isCurrent: boolean;
  totalAmount: number | null;
  currency: string;
  approvalInstanceId: string | null;
  rowVersion: number;
  lineCount: number;
  createdAt: string;
}

export interface BudgetLine {
  id: string;
  workPackageId: string;
  costCodeId: string;
  material: number | null;
  labour: number | null;
  subcontract: number | null;
  equipment: number | null;
  other: number | null;
  totalAmount: number | null;
  budgetQty: number | null;
  budgetUnitRate: number | null;
  unitCode: string | null;
  referenceStatus: string;
}

export interface BudgetLineInput {
  workPackageId: string;
  costCodeId: string;
  material: number;
  labour: number;
  subcontract: number;
  equipment: number;
  other: number;
  budgetQty?: number | null;
  budgetUnitRate?: number | null;
  unitCode?: string | null;
}

export interface Budget extends Omit<BudgetSummary, "lineCount" | "createdAt"> {
  lines: BudgetLine[];
}

export async function listBudgets(projectId: string, signal?: AbortSignal): Promise<BudgetSummary[]> {
  const res = await apiRequest<BudgetSummary[]>("/api/v1/cost/budgets", {
    query: { projectId },
    signal,
  });
  return res.data ?? [];
}

export async function getBudget(id: string, signal?: AbortSignal): Promise<Budget> {
  const res = await apiRequest<Budget>(`/api/v1/cost/budgets/${id}`, { signal });
  return res.data;
}

export async function createBudget(projectId: string): Promise<Budget> {
  const res = await openapiRequest("/api/v1/cost/budgets", "post", {
    body: { projectId, supersedesId: null, changeReason: null },
    headers: { "Idempotency-Key": crypto.randomUUID() },
  });
  return res.data as unknown as Budget;
}

export async function createBudgetVersion(
  id: string,
  body: { projectId: string; changeReason: string },
): Promise<Budget> {
  const res = await openapiRequest("/api/v1/cost/budgets/{id}/versions", "post", {
    pathParams: { id },
    body: {
      projectId: body.projectId,
      supersedesId: id,
      changeReason: body.changeReason,
    },
  });
  return res.data as unknown as Budget;
}

export async function replaceBudgetLines(
  id: string,
  lines: BudgetLineInput[],
  ifMatch: string,
): Promise<Budget> {
  const res = await openapiRequest("/api/v1/cost/budgets/{id}/lines", "put", {
    pathParams: { id },
    body: {
      lines: lines.map((l) => ({
        workPackageId: l.workPackageId,
        costCodeId: l.costCodeId,
        material: l.material,
        labour: l.labour,
        subcontract: l.subcontract,
        equipment: l.equipment,
        other: l.other,
        budgetQty: l.budgetQty ?? null,
        budgetUnitRate: l.budgetUnitRate ?? null,
        unitCode: l.unitCode ?? null,
      })),
    },
    ifMatch,
  });
  return res.data as unknown as Budget;
}

export async function removeBudgetLine(
  id: string,
  lineId: string,
  ifMatch: string,
): Promise<Budget> {
  const res = await openapiRequest("/api/v1/cost/budgets/{id}/lines/{lineId}", "delete", {
    pathParams: { id, lineId },
    ifMatch,
  });
  return res.data as unknown as Budget;
}

export async function submitBudget(id: string, ifMatch?: string): Promise<Budget> {
  const res = await openapiRequest("/api/v1/cost/budgets/{id}/submit", "post", {
    pathParams: { id },
    ifMatch,
    headers: { "Idempotency-Key": crypto.randomUUID() },
  });
  return res.data as unknown as Budget;
}

export async function cancelBudget(id: string, ifMatch: string): Promise<Budget> {
  const res = await openapiRequest("/api/v1/cost/budgets/{id}/cancel", "post", {
    pathParams: { id },
    ifMatch,
  });
  return res.data as unknown as Budget;
}
