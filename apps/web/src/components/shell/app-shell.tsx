import { Suspense, type ReactNode } from "react";
import { MotionProvider } from "@/components/motion/provider";
import { CrumbLabelProvider } from "./crumb-label-context";
import { MobileNav } from "./mobile-nav";
import { Rail } from "./rail";
import { ShellBreadcrumbs } from "./shell-breadcrumbs";
import { SiteDate } from "./site-date";
import { TopBar } from "./top-bar";

export function AppShell({ children }: { children: ReactNode }) {
  return (
    <CrumbLabelProvider>
      <div className="bg-blueprint flex min-h-dvh">
        <a
          href="#main-content"
          className="sr-only focus:not-sr-only focus:fixed focus:start-4 focus:top-4 focus:z-50 focus:rounded-md focus:bg-card focus:px-4 focus:py-2 focus:text-sm focus:font-semibold focus:text-foreground focus:shadow-hair"
        >
          Skip to content
        </a>
        <Rail />
        <div className="flex min-w-0 flex-1 flex-col">
          <TopBar
            dateSlot={
              <Suspense fallback={<span className="num invisible text-sm">0000-00-00</span>}>
                <SiteDate />
              </Suspense>
            }
          />
          <main id="main-content" className="flex flex-col gap-4 px-4 py-5 pb-24 sm:gap-6 sm:px-6 sm:py-6 md:pb-6 lg:px-8">
            <ShellBreadcrumbs />
            <MotionProvider>{children}</MotionProvider>
          </main>
          <MobileNav />
        </div>
      </div>
    </CrumbLabelProvider>
  );
}