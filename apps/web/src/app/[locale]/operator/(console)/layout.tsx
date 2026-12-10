import type { ReactNode } from "react";
import { ToastProvider } from "@/components/ui/toast";
import { OperatorShell } from "@/features/operator/operator-shell";

export const instant = false;

export default function OperatorConsoleLayout({ children }: { children: ReactNode }) {
  return (
    <ToastProvider>
      <OperatorShell>{children}</OperatorShell>
    </ToastProvider>
  );
}
