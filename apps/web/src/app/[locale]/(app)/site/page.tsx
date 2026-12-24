import type { Metadata } from "next";
import { SiteBoard } from "@/features/schedule/components/site-board";

export const instant = false;
export const metadata: Metadata = { title: "Site" };

export default function SitePage() {
  return <SiteBoard />;
}
