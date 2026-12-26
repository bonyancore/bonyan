"use client";

import * as React from "react";
import { useTranslations } from "next-intl";
import { StatusChip } from "./status-chip";
import type { SemanticState } from "@/lib/status";
import {
  stateForApprovalStatus,
  stateForBaselineStatus,
  stateForExceptionState,
  stateForPaymentApplicationStatus,
  stateForPaymentBatchStatus,
  stateForProgressEntryStatus,
  stateForProjectStatus,
  stateForPurchaseOrderStatus,
  stateForPurchaseRequestStatus,
  stateForRfqStatus,
  stateForSiteRequestStatus,
  stateForSupplierInvoiceStatus,
  stateForVariationStatus,
} from "@/lib/status-maps";

export type RecordStatusDomain =
  | "project"
  | "purchaseOrder"
  | "purchaseRequest"
  | "rfq"
  | "supplierInvoice"
  | "paymentBatch"
  | "siteRequest"
  | "progressEntry"
  | "approval"
  | "variation"
  | "baseline"
  | "paymentApplication"
  | "exception";

const DOMAIN_MAP: Record<RecordStatusDomain, (status: string | null | undefined) => SemanticState> = {
  project: stateForProjectStatus,
  purchaseOrder: stateForPurchaseOrderStatus,
  purchaseRequest: stateForPurchaseRequestStatus,
  rfq: stateForRfqStatus,
  supplierInvoice: stateForSupplierInvoiceStatus,
  paymentBatch: stateForPaymentBatchStatus,
  siteRequest: stateForSiteRequestStatus,
  progressEntry: stateForProgressEntryStatus,
  approval: stateForApprovalStatus,
  variation: stateForVariationStatus,
  baseline: stateForBaselineStatus,
  paymentApplication: stateForPaymentApplicationStatus,
  exception: stateForExceptionState,
};

function normalizeKey(value: string | null | undefined): string {
  return (value ?? "").trim().toLowerCase().replace(/[\s-]+/g, "_");
}

function fallbackLabel(value: string | null | undefined): string {
  if (!value) {
    return "—";
  }
  return value.replace(/[_-]+/g, " ").trim();
}

export interface RecordStatusProps {
  domain: RecordStatusDomain;
  value: string | null | undefined;
  className?: string;
}

export function RecordStatus({ domain, value, className }: RecordStatusProps) {
  const t = useTranslations("status");
  const normalized = normalizeKey(value);
  const state = DOMAIN_MAP[domain](value);
  const key = `${domain}.${normalized}` as Parameters<typeof t>[0];
  const label = normalized && t.has(key) ? t(key) : fallbackLabel(value);

  return (
    <StatusChip state={state} className={className}>
      {label}
    </StatusChip>
  );
}
