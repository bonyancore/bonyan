import type { Metadata } from "next";
import { TradeDetailView } from "@/features/projects/trade-detail-view";

export const instant = false;
export const metadata: Metadata = { title: "Trade detail" };

export default async function TradeDetailPage({
  params,
}: {
  params: Promise<{ id: string; wpId: string }>;
}) {
  const { id, wpId } = await params;
  return <TradeDetailView projectId={id} workPackageId={wpId} />;
}
