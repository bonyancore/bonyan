"use client";

import * as React from "react";
import { ChevronLeft } from "lucide-react";
import { useTranslations } from "next-intl";
import { getBreadcrumbsChain, matchRouteNode } from "@/config/navigation";
import { Link, usePathname } from "@/i18n/navigation";
import { useAuth } from "@/features/auth/auth-provider";
import { Breadcrumbs, type BreadcrumbItem } from "./breadcrumbs";
import { useCrumbLabels } from "./crumb-label-context";

function isDynamicId(segment: string): boolean {
  return (
    /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(
      segment,
    ) || /^[0-9a-f]{24,}$/i.test(segment)
  );
}

export function ShellBreadcrumbs() {
  const pathname = usePathname();
  const tNav = useTranslations("nav");
  const { can, isAuthenticated } = useAuth();
  const labels = useCrumbLabels();

  const node = React.useMemo(() => matchRouteNode(pathname), [pathname]);

  if (!node || !node.parent) {
    return null;
  }

  const chain = getBreadcrumbsChain(node);
  const pathSegments = pathname.split("/").filter(Boolean);
  const lastSegment = pathSegments[pathSegments.length - 1];

  const items: BreadcrumbItem[] = chain.map((entry, idx) => {
    const isLast = idx === chain.length - 1;
    const isDynamic = entry.path.includes("[");
    const dynamicValue =
      isDynamic && lastSegment ? labels[lastSegment] : undefined;

    let label = dynamicValue;
    if (!label) {
      if (isDynamic && lastSegment && !isDynamicId(lastSegment)) {
        label = lastSegment;
      } else {
        const key = entry.labelKey as Parameters<typeof tNav>[0];
        label = tNav.has(key) ? tNav(key) : entry.labelKey;
      }
    }

    const canAccess = (() => {
      if (!entry.permission || !isAuthenticated) {
        return true;
      }
      const perms: string[] = Array.isArray(entry.permission)
        ? [...(entry.permission as readonly string[])]
        : [entry.permission as string];
      return perms.some((p) => can(p));
    })();

    const href = !isLast && !isDynamic && canAccess ? entry.path : undefined;

    return { label, href };
  });

  const parentCrumb = items.length >= 2 ? items[items.length - 2] : undefined;

  return (
    <div className="mb-1">
      {parentCrumb?.href ? (
        <Link
          href={parentCrumb.href}
          className="inline-flex items-center gap-1 text-caption font-medium text-muted-foreground hover:text-foreground sm:hidden"
        >
          <ChevronLeft className="size-4 rtl:rotate-180" aria-hidden />
          <span>{parentCrumb.label}</span>
        </Link>
      ) : null}
      <Breadcrumbs items={items} className="hidden sm:block" />
    </div>
  );
}
