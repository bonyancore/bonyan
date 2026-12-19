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
  FileText,
} from "lucide-react";
import { PERMISSIONS, type PermissionCode } from "@/features/authorization";

export const sections = ["procurement", "money", "documents", "projects"] as const;

export type Section = (typeof sections)[number];

export const isSection = (value: string): value is Section => sections.includes(value as Section);

export type NavGroup =
  | "command"
  | "work"
  | "projects"
  | "site"
  | "procurement"
  | "commercial"
  | "control"
  | "admin";

export interface NavItemConfig {
  key: "home" | "tasks" | "procurement" | "site" | "money" | "documents" | "contracts" | "projects" | "reporting" | "portfolio" | "system";
  href: string;
  icon: typeof House;
  moduleCode?: string;
  group: NavGroup;
  /** Permission(s); item is hidden unless the user has at least one. */
  permission?: PermissionCode | readonly PermissionCode[];
  /** Hide from navigation while keeping the route reachable. */
  hidden?: boolean;
}

export const navItems: readonly NavItemConfig[] = [
  { key: "home", href: "/dashboard", icon: House, group: "command" },
  { key: "portfolio", href: "/portfolio", icon: BarChart3, moduleCode: "reporting", group: "command" },
  { key: "tasks", href: "/tasks", icon: ListChecks, group: "work", hidden: true },
  { key: "procurement", href: "/procurement", icon: ShoppingBag, moduleCode: "procurement", group: "procurement" },
  { key: "site", href: "/site", icon: HardHat, moduleCode: "planning", group: "site" },
  { key: "money", href: "/money", icon: Banknote, moduleCode: "cost", group: "commercial" },
  { key: "documents", href: "/documents", icon: ShieldCheck, moduleCode: "docs", group: "commercial" },
  { key: "contracts", href: "/contracts", icon: FileText, moduleCode: "contracts", group: "commercial", permission: PERMISSIONS.CONTRACTS_CONTRACT_VIEW },
  { key: "reporting", href: "/reporting/exceptions", icon: BarChart3, moduleCode: "reporting", group: "control" },
  { key: "projects", href: "/projects", icon: LayoutGrid, group: "projects" },
  {
    key: "system",
    href: "/system",
    icon: Settings,
    group: "admin",
    permission: [
      PERMISSIONS.USER_VIEW,
      PERMISSIONS.ROLE_VIEW,
      PERMISSIONS.AUDIT_VIEW,
      PERMISSIONS.APPROVAL_POLICY_VIEW,
      PERMISSIONS.APPROVAL_DECIDE,
      PERMISSIONS.APPROVAL_VIEW_ALL,
    ],
  },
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
