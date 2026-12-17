export const instant = false;
import { notFound } from "next/navigation";
import { TenantDetailPage } from "@/features/operator/tenant-detail-page";

export default async function OperatorTenantDetailPage({
  params,
  searchParams,
}: {
  params: Promise<{ id: string; locale: string }>;
  searchParams: Promise<{ tab?: string }>;
}) {
  const { id } = await params;
  const { tab } = await searchParams;
  
  if (!id) {
    notFound();
  }

  return <TenantDetailPage tenantId={id} initialTab={tab} />;
}