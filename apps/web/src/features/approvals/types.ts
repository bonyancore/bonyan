import type { components } from "@contracts/openapi/v1";

export type CreateApprovalPolicyRequest = components["schemas"]["CreateApprovalPolicyRequest"];
export type ApprovalSimulationRequest = components["schemas"]["ApprovalSimulationRequest"];
export type ApprovalDecisionRequest = components["schemas"]["ApprovalDecisionRequest"];
export type ApprovalBacklogRowDto = components["schemas"]["ApprovalBacklogRowDto"];

export interface ApprovalStepDto {
  order: number;
  approverSource: string;
  approverIds: string[];
  limitAmount: number | null;
}

export interface ApprovalPolicyDto {
  id: string;
  code: string;
  recordType: string;
  minAmount: number;
  maxAmount: number | null;
  currency: string;
  projectId: string | null;
  trade: string | null;
  priority: number;
  isActive: boolean;
  effectiveFrom: string;
  effectiveTo: string | null;
  version: number;
  steps: ApprovalStepDto[];
}

export interface ApprovalInstanceDto {
  id: string;
  recordType: string;
  recordId: string;
  projectId: string | null;
  amount: number;
  currency: string;
  status: string;
  requestedBy: string;
  policyCode: string;
  policyVersion: number;
  rowVersion: number;
  requestedAt: string;
  approverIds: string[];
  activeStepStatus: string | null;
}

export interface ApprovalSimulationResponse {
  policyCode: string | null;
  policyVersion: number | null;
  amount: number | null;
  approverIds: string[];
  message: string | null;
}
