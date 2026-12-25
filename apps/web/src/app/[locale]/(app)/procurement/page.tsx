import type { Metadata } from "next";
import { ProcurementBoard } from "@/features/purchase-orders/components/procurement-board";

export const instant = false;
export const metadata: Metadata = { title: "Procurement" };

export default function ProcurementPage() {
  return <ProcurementBoard />;
}
