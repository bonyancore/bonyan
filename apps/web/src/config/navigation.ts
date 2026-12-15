import {
  Banknote,
  BarChart3,
  HardHat,
  House,
  LayoutGrid,
  ListChecks,
  Settings,
  ShieldCheck,
  ShoppingBag,
} from "lucide-react";
import { PERMISSIONS, type PermissionCode } from "@/features/authorization";

export const sections = ["procurement", "money", "quality", "projects"] as const;

export type Section = (typeof sections)[number];

export const isSection = (value: string): value is Section => sections.includes(value as Section);

export interface NavItemConfig {
  key: "home" | "tasks" | "procurement" | "site" | "money" | "quality" | "projects" | "reporting" | "system";
  href: string;
  icon: typeof House;
  moduleCode?: string;
}

export const navItems: readonly NavItemConfig[] = [
  { key: "home", href: "/dashboard", icon: House },
  { key: "tasks", href: "/tasks", icon: ListChecks },
  { key: "procurement", href: "/procurement", icon: ShoppingBag, moduleCode: "procurement" },
  { key: "site", href: "/site", icon: HardHat, moduleCode: "planning" },
  { key: "money", href: "/money", icon: Banknote, moduleCode: "cost" },
  { key: "quality", href: "/quality", icon: ShieldCheck, moduleCode: "quality" },
  { key: "reporting", href: "/reporting/exceptions", icon: BarChart3, moduleCode: "reporting" },
  { key: "projects", href: "/projects", icon: LayoutGrid },
  { key: "system", href: "/system", icon: Settings },
];

export interface SystemTabConfig {
  slug: string;
  key: "roles" | "approvals" | "automation" | "masterData" | "notifications" | "users" | "audit";
  permission?: PermissionCode | readonly PermissionCode[];
  hidden?: boolean;
}

export const systemTabs: readonly SystemTabConfig[] = [
  { slug: "roles", key: "roles", permission: PERMISSIONS.ROLE_VIEW },
  { slug: "approvals", key: "approvals", permission: [
    PERMISSIONS.APPROVAL_POLICY_VIEW,
    PERMISSIONS.APPROVAL_DECIDE,
    PERMISSIONS.APPROVAL_VIEW_ALL,
    PERMISSIONS.REPORTING_APPROVAL_BACKLOG_VIEW,
  ] },
  { slug: "master-data", key: "masterData" },
  { slug: "automation", key: "automation", hidden: true },
  { slug: "notifications", key: "notifications" },
  { slug: "users", key: "users", permission: PERMISSIONS.USER_VIEW },
  { slug: "audit", key: "audit", permission: PERMISSIONS.AUDIT_VIEW },
];

export const isActive = (pathname: string, href: string) =>
  href === "/dashboard" ? pathname === "/dashboard" : pathname === href || pathname.startsWith(`${href}/`);
