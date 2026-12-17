export const instant = false;
import { PlanEditPage } from "@/features/operator/plan-edit-page";

export default async function OperatorEditPlanPage({
  params,
}: {
  params: Promise<{ code: string }>;
}) {
  const { code } = await params;
  return <PlanEditPage code={code} />;
}
