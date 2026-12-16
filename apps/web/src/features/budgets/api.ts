import { apiRequest } from "@/lib/api/client";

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
