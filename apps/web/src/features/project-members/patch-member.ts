import type { UpdateProjectMemberBody } from "./api";

export interface PatchMemberInput {
  roleCodes?: string[];
  canSeeCosts?: boolean | null;
  endedOn?: string | null;
}

export function buildUpdateProjectMemberPayload(
  input: PatchMemberInput,
): UpdateProjectMemberBody {
  const payload: Record<string, unknown> = {};

  if (input.roleCodes !== undefined) {
    payload.roleCodes = input.roleCodes;
  }
  if (input.canSeeCosts !== undefined) {
    payload.canSeeCosts = input.canSeeCosts;
  }
  if ("endedOn" in input && input.endedOn !== undefined) {
    payload.endedOn = input.endedOn;
  }

  return payload as UpdateProjectMemberBody;
}
