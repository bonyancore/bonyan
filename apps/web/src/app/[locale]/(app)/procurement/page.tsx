import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { Building2, CreditCard, FilePlus2, FileSpreadsheet, FileText, PackageCheck, ShoppingCart } from "lucide-react";
import { Card } from "@/components/ui/card";
import { PageHeader } from "@/components/shell/page-header";
import { ProcurementNav } from "@/features/purchase-orders/components/procurement-nav";
import { Link } from "@/i18n/navigation";

export const instant = false;
export const metadata: Metadata = { title: "Procurement" };

export default async function ProcurementPage() {
  const t = await getTranslations("procurementHome");
  const ts = await getTranslations("suppliers");
  const nav = await getTranslations("nav");

  return (
    <>
      <ProcurementNav />
      <PageHeader
        title={t("title")}
        subtitle={t("subtitle")}
        breadcrumbs={[{ label: nav("home"), href: "/dashboard" }, { label: t("title") }]}
      />
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
        <Link href="/procurement/purchase-requests/new" className="block focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring">
          <Card className="flex h-full flex-col gap-2 p-5 transition-colors hover:bg-hover">
            <FilePlus2 className="h-5 w-5 text-primary" aria-hidden />
            <h2 className="text-h2 text-foreground">{t("purchaseRequestsTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("purchaseRequestsBody")}</p>
          </Card>
        </Link>
        <Link href="/procurement/rfqs" className="block focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring">
          <Card className="flex h-full flex-col gap-2 p-5 transition-colors hover:bg-hover">
            <FileSpreadsheet className="h-5 w-5 text-primary" aria-hidden />
            <h2 className="text-h2 text-foreground">{t("rfqsTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("rfqsBody")}</p>
          </Card>
        </Link>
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
        <Link href="/procurement/goods-receipts" className="block focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring">
          <Card className="flex h-full flex-col gap-2 p-5 transition-colors hover:bg-hover">
            <PackageCheck className="h-5 w-5 text-primary" aria-hidden />
            <h2 className="text-h2 text-foreground">{t("goodsReceiptsTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("goodsReceiptsBody")}</p>
          </Card>
        </Link>
        <Link href="/procurement/supplier-invoices" className="block focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring">
          <Card className="flex h-full flex-col gap-2 p-5 transition-colors hover:bg-hover">
            <FileText className="h-5 w-5 text-primary" aria-hidden />
            <h2 className="text-h2 text-foreground">{t("supplierInvoicesTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("supplierInvoicesBody")}</p>
          </Card>
        </Link>
        <Link href="/procurement/payment-batches" className="block focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ring">
          <Card className="flex h-full flex-col gap-2 p-5 transition-colors hover:bg-hover">
            <CreditCard className="h-5 w-5 text-primary" aria-hidden />
            <h2 className="text-h2 text-foreground">{t("paymentBatchesTitle")}</h2>
            <p className="text-caption text-muted-foreground">{t("paymentBatchesBody")}</p>
          </Card>
        </Link>
      </div>
    </>
  );
}
