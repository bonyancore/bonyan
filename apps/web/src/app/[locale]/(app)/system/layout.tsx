import type { ReactNode } from "react";
import { SystemTabsNav } from "@/components/shell/system-tabs-nav";

export const instant = false;

export default function SystemLayout({ children }: { children: ReactNode }) {
  return (
    <>
      <SystemTabsNav />
      {children}
    </>
  );
}
