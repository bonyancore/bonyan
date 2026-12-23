"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useRouter } from "next/navigation";
import { AlertTriangle, Inbox } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { EmptyState } from "@/components/ui/empty-state";
import { PageHeader } from "@/components/shell/page-header";
import { useAuth } from "@/features/auth/auth-provider";
import { PERMISSIONS } from "@/features/authorization";
import { useContract } from "../queries";
import { formatNumber, formatDateValue } from "@/lib/format";
import { resolveErrorKey } from "@/lib/api/errors";
import { RevenueJourney } from "./revenue-journey";
import {
  useMeasurementSheets,
  useMeasurementLines,
  useUpdateMeasurementLine,
  useVerifyMeasurementSheet,
  useReopenMeasurementSheet,
  useApplyMeasurementSuggestions,
  useVerifyMeasurementLine,
  useMeasurementSheetRevisions,
} from "../queries";

export function MeasurementSheetDetail({ contractId, sheetId }: { contractId: string; sheetId: string }) {
  const t = useTranslations("contracts");
  const tErrors = useTranslations("errors");
  const nav = useTranslations("nav");
  const locale = useLocale();
  const { user, can } = useAuth();
  const numerals = user?.numerals ?? null;
  const router = useRouter();
  const contractQuery = useContract(contractId);
  const sheetsQuery = useMeasurementSheets(contractId);
  const sheet = (sheetsQuery.data ?? []).find((s) => s.id === sheetId);
  const query = useMeasurementLines(sheetId);
  const revisionsQuery = useMeasurementSheetRevisions(sheetId);
  const updateMutation = useUpdateMeasurementLine();
  const verifyMutation = useVerifyMeasurementSheet();
  const reopenMutation = useReopenMeasurementSheet();
  const applySuggestionsMutation = useApplyMeasurementSuggestions();
  const verifyLineMutation = useVerifyMeasurementLine();
  const [editing, setEditing] = useState<Record<string, string>>({});

  const lines = query.data ?? [];
  const isDraft = sheet?.status === "draft";
  const canEdit = can(PERMISSIONS.CONTRACTS_MEASUREMENT_EDIT) && isDraft;
  const canVerify = can(PERMISSIONS.CONTRACTS_MEASUREMENT_VERIFY) && isDraft;
  const canCorrect = can(PERMISSIONS.CONTRACTS_MEASUREMENT_CORRECT) && !isDraft;

  return (
    <>
      <PageHeader
        title={t("measurementSheetTitle")}
        subtitle={sheet ? `${sheet.sheetNumber} · ${sheet.status} · ${formatDateValue(sheet.periodStart, { locale, numerals, dateStyle: "short" })} - ${formatDateValue(sheet.periodEnd, { locale, numerals, dateStyle: "short" })}` : sheetId}
        breadcrumbs={[
          { label: nav("home"), href: "/dashboard" },
          { label: t("title"), href: "/contracts" },
          { label: t("measurementSheetsTitle"), href: `/contracts/${contractId}/measurements` },
          { label: t("measurementSheetTitle") },
        ]}
      />
      <div className="space-y-4">
        <Card className="p-4 space-y-1">
          <div className="text-caption text-muted-foreground">{t("contract")}</div>
          <div className="text-ui">{contractQuery.data?.contractNumber ?? contractId}</div>
          <div className="text-caption text-muted-foreground">{t("project")}</div>
          <div className="text-ui">{contractQuery.data?.projectId ?? "—"}</div>
          <div className="text-caption text-muted-foreground">{t("boq")}</div>
          <Button size="sm" variant="outline" onClick={() => router.push(`/contracts/${contractId}/boq`)}>{t("openBoq")}</Button>
          {sheet?.lockedByApplicationId ? (
            <>
              <div className="text-caption text-muted-foreground">{t("lockedByApplication")}</div>
              <div className="text-ui">{sheet.lockedByApplicationId}</div>
            </>
          ) : null}
        </Card>

        <RevenueJourney
          contractId={contractId}
          measurementSheetId={sheetId}
          applicationId={sheet?.lockedByApplicationId ?? undefined}
        />

        <Card className="p-4 space-y-2">
          <div className="text-caption text-muted-foreground">{t("measurementRevisionHistory")}</div>
          {revisionsQuery.isLoading ? (
            <div className="text-ui text-muted-foreground">{t("loading")}</div>
          ) : (revisionsQuery.data ?? []).length === 0 ? (
            <div className="text-ui text-muted-foreground">{t("measurementRevisionHistoryEmpty")}</div>
          ) : (
            <ul className="space-y-1 text-ui">
              {(revisionsQuery.data ?? []).map((r) => (
                <li key={r.id} className="flex flex-col gap-0.5 border-b border-border pb-1 last:border-0">
                  <span className="font-medium">{r.action}</span>
                  <span className="text-caption text-muted-foreground">
                    {r.occurredAt}{r.actorId ? ` · ${r.actorId}` : ""}{r.previousStatus || r.newStatus ? ` · ${r.previousStatus ?? "—"} → ${r.newStatus ?? "—"}` : ""}
                  </span>
                  {r.details ? <span className="text-caption text-muted-foreground">{r.details}</span> : null}
                </li>
              ))}
            </ul>
          )}
        </Card>

        <div className="flex gap-2">
          {canEdit ? (
            <Button variant="outline" size="sm" onClick={() => applySuggestionsMutation.mutate({ sheetId })} disabled={applySuggestionsMutation.isPending}>{t("applySuggestions")}</Button>
          ) : null}
          {canVerify ? (
            <Button variant="outline" size="sm" onClick={() => verifyMutation.mutate(sheetId)} disabled={verifyMutation.isPending}>{t("verifySheet")}</Button>
          ) : null}
          {canCorrect ? (
            <Button variant="outline" size="sm" onClick={() => reopenMutation.mutate(sheetId)} disabled={reopenMutation.isPending}>{t("reopenSheet")}</Button>
          ) : null}
        </div>

        {query.isLoading ? (
          <div className="space-y-2" role="status" aria-live="polite">{[0, 1, 2].map((i) => <Card key={i} className="h-20 animate-pulse" />)}</div>
        ) : query.isError ? (
          <Card className="flex flex-wrap items-center justify-between gap-3 border-s-4 border-danger-700 p-4">
            <div className="flex items-center gap-2 text-ui text-danger-900">
              <AlertTriangle className="h-4 w-4" />
              <span role="alert">{tErrors(resolveErrorKey(query.error))}</span>
            </div>
          </Card>
        ) : lines.length === 0 ? (
          <EmptyState icon={<Inbox className="h-6 w-6" />} title={t("noMeasurementLines")} description={t("noMeasurementLinesBody")} />
        ) : (
          <Card className="overflow-hidden">
            <div className="overflow-x-auto">
              <table className="w-full min-w-[1100px] border-collapse text-ui">
                <thead>
                  <tr className="border-b border-border text-start text-caption text-muted-foreground">
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("itemNo")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("description")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("unit")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("previousQty")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("currentQty")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("cumulativeQty")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("suggestedQty")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("evidence")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("correctionReason")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("verified")}</th>
                    <th scope="col" className="px-4 py-2.5 text-start font-medium">{t("actions")}</th>
                  </tr>
                </thead>
                <tbody>
                  {lines.map((line) => (
                    <tr key={line.id} className="border-b border-border last:border-0">
                      <td className="px-4 py-3 font-medium text-foreground">{line.itemNo}</td>
                      <td className="px-4 py-3 text-muted-foreground">{line.descriptionEn ?? line.descriptionAr ?? "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{line.unitCode}</td>
                      <td className="px-4 py-3 text-muted-foreground">{formatNumber(line.previousQty, { locale, numerals, maximumFractionDigits: 6 })}</td>
                      <td className="px-4 py-3 text-muted-foreground">
                        {canEdit ? (
                          <input
                            type="number"
                            className="h-8 w-24 rounded border px-2"
                            value={editing[line.id] ?? String(line.currentQty)}
                            onChange={(e) => setEditing((prev) => ({ ...prev, [line.id]: e.target.value }))}
                          />
                        ) : (
                          formatNumber(line.currentQty, { locale, numerals, maximumFractionDigits: 6 })
                        )}
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">{formatNumber(line.cumulativeQty, { locale, numerals, maximumFractionDigits: 6 })}</td>
                      <td className="px-4 py-3 text-muted-foreground">{line.suggestedQty !== null ? formatNumber(line.suggestedQty, { locale, numerals, maximumFractionDigits: 6 }) : "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{line.sourceFactIds && line.sourceFactIds.length > 0 ? line.sourceFactIds.join(", ") : "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{line.correctionReason ?? "—"}</td>
                      <td className="px-4 py-3 text-muted-foreground">{line.isVerified ? t("yes") : t("no")}{line.overBoq ? ` (${t("overBoq")})` : ""}</td>
                      <td className="px-4 py-3">
                        {can(PERMISSIONS.CONTRACTS_MEASUREMENT_VERIFY) && isDraft ? (
                          <Button size="sm" variant="outline" disabled={verifyLineMutation.isPending} onClick={() => verifyLineMutation.mutate({ sheetId, lineId: line.id })}>{t("verifyLine")}</Button>
                        ) : null}
                        {canEdit ? (
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={updateMutation.isPending}
                            onClick={() => {
                              const value = Number(editing[line.id] ?? line.currentQty);
                              updateMutation.mutate({ sheetId, lineId: line.id, body: { currentQty: value } });
                            }}
                          >
                            {t("save")}
                          </Button>
                        ) : "—"}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </Card>
        )}
      </div>
    </>
  );
}