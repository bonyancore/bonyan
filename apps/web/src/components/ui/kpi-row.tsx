import * as React from "react";
import { cn } from "@/lib/utils";

export interface KpiRowProps extends React.HTMLAttributes<HTMLDivElement> {
  children: React.ReactNode;
}

export function KpiRow({ children, className, ...props }: KpiRowProps) {
  return (
    <div
      className={cn("grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-4", className)}
      {...props}
    >
      {children}
    </div>
  );
}
