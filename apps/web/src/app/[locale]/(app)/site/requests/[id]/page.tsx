import { notFound } from "next/navigation";
import { Suspense } from "react";
import { RequirePermission } from "@/features/auth/guard";
import { SiteRequestDetail } from "@/features/site-requests/components/site-request-detail";

export const instant = false;

export default async function SiteRequestDetailPage({
  params,
}: {
  params: Promise<{ id: string }>;
}) {
  const { id } = await params;
  if (!id) notFound();

  return (
    <Suspense fallback={null}>
      <RequirePermission permission="planning.site_request.view">
        <SiteRequestDetail requestId={id} />
      </RequirePermission>
    </Suspense>
  );
}
