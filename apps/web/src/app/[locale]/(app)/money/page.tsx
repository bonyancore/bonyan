import type { Metadata } from "next";
import { MoneyHub } from "@/features/money/money-hub";

export const instant = false;
export const metadata: Metadata = { title: "Money" };

export default function MoneyPage() {
  return <MoneyHub />;
}
