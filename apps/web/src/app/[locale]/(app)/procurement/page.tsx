import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { Building2, ShoppingCart } from "lucide-react";
import { Card } from "@/components/ui/card";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { Link } from "@/i18n/navigation";

export const instant = false;
export const metadata: Metadata = { title: "Procurement" };

export default async function ProcurementPage() {
  const t = await getTranslations("procurementHome");
  const ts = await getTranslations("suppliers");

  return (
    <>
      <ProcurementNav />
      <PageHeader title={t("title")} subtitle={t("subtitle")} />
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <Link href="/procurement/purchase-orders" className="block focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring">
          <Card className="flex h-full flex-col gap-2 p-5 transition-colors hover:bg-hover">
            <ShoppingCart className="h-5 w-5 text-primary" aria-hidden />
            <h2 className="text-h2 text-foreground">{t("purchaseOrdersTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("purchaseOrdersBody")}</p>
          </Card>
        </Link>
        <Link href="/procurement/suppliers" className="block focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring">
          <Card className="flex h-full flex-col gap-2 p-5 transition-colors hover:bg-hover">
            <Building2 className="h-5 w-5 text-primary" aria-hidden />
            <h2 className="text-h2 text-foreground">{ts("title")}</h2>
            <p className="text-caption text-muted-foreground">{ts("subtitle")}</p>
          </Card>
        </Link>
      </div>
    </>
  );
}
