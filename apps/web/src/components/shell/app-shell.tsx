import { Suspense, type ReactNode } from "react";
import { MotionProvider } from "@/components/motion/provider";
import { Rail } from "./rail";
import { SiteDate } from "./site-date";
import { TopBar } from "./top-bar";

export function AppShell({ children }: { children: ReactNode }) {
  return (
    <div className="bg-blueprint flex min-h-dvh">
      <Rail />
      <div className="flex min-w-0 flex-1 flex-col">
        <TopBar
          dateSlot={
            <Suspense fallback={<span className="num invisible text-sm">0000-00-00</span>}>
              <SiteDate />
            </Suspense>
          }
        />
        <main className="flex flex-col gap-6 px-8 py-6">
          <MotionProvider>{children}</MotionProvider>
        </main>
      </div>
    </div>
  );
}
