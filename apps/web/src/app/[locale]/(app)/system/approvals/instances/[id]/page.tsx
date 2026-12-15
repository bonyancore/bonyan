import { RequirePermission } from "@/features/auth/guard";
import { PERMISSIONS } from "@/features/authorization";
import { ApprovalDecision } from "@/features/approvals/approval-decision";

export const instant = false;

export default async function ApprovalInstancePage({
  params,
}: PageProps<"/[locale]/system/approvals/instances/[id]">) {
  const { id } = await params;

  return (
    <RequirePermission permission={[PERMISSIONS.APPROVAL_DECIDE, PERMISSIONS.APPROVAL_VIEW_ALL]}>
      <ApprovalDecision instanceId={id} />
    </RequirePermission>
  );
}
