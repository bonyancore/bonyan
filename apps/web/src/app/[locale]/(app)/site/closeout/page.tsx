import type { Metadata } from "next";
import { CloseoutView } from "@/features/closeout/closeout-view";

export const instant = false;
export const metadata: Metadata = { title: "Close-out" };

export default function CloseoutPage() {
  return <CloseoutView />;
}
