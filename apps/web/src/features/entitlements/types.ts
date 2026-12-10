export type EffectiveEntitlementStatus =
  | "NotEnabled"
  | "Trial"
  | "Active"
  | "ReadOnly"
  | "Suspended";

export type EntitlementStatus = "Trial" | "Active" | "ReadOnly" | "Suspended";
export type EntitlementSource = "Plan" | "Addon" | "Trial" | "Promo" | "Manual";
export type ModuleKind = "Foundation" | "Module" | "Addon";

export interface SectionCatalogDto {
  code: string;
  nameAr: string;
  nameEn: string;
  sortOrder: number;
}

export interface ModuleEntitlementDto {
  moduleCode: string;
  sectionCode: string;
  kind: ModuleKind;
  storedStatus: EntitlementStatus | null;
  effectiveStatus: EffectiveEntitlementStatus;
  source: EntitlementSource | null;
  planCode: string | null;
  startsOn: string | null;
  endsOn: string | null;
  features: string[];
  limits: Record<string, number>;
}

export interface EntitlementSnapshotDto {
  tenantId: string;
  planCode: string;
  version: number;
  evaluatedOn: string;
  sections: SectionCatalogDto[];
  modules: ModuleEntitlementDto[];
}
