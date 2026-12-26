"use client";

import { useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { Card } from "@/components/ui/card";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { useAuthStore } from "@/features/auth/store";
import { useActiveProject } from "@/features/projects/active-project";
import { getPurchaseOrder } from "@/features/purchase-orders/api";
import { getGoodsReceipt, listGoodsReceipts } from "@/features/goods-receipts/api";
import { tenantQueryKey } from "@/features/tenancy";
import { resolveErrorKey } from "@/lib/api/errors";
import { createReturnNote, updateReturnNote, type ReturnNoteDetail } from "./api";

export function ReturnNoteForm({
  existing,
  onDone,
}: {
  existing?: ReturnNoteDetail;
  onDone: (note?: ReturnNoteDetail) => void;
}) {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const { activeProjectId } = useActiveProject();
  const qc = useQueryClient();

  const [goodsReceiptId, setGoodsReceiptId] = useState(existing?.goodsReceiptId ?? "");
  const [returnDate, setReturnDate] = useState(
    existing?.returnDate ?? new Date().toISOString().slice(0, 10),
  );
  const [reason, setReason] = useState(existing?.reason ?? "");
  const [comment, setComment] = useState(existing?.comment ?? "");
  const [quantities, setQuantities] = useState<Record<string, number>>({});
  const [error, setError] = useState<string | null>(null);

  const projectId = existing?.projectId ?? activeProjectId;

  const receiptsQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "goods-receipts", projectId ?? ""),
    queryFn: ({ signal }) => listGoodsReceipts({ projectId: projectId!, pageSize: 100 }, signal),
    enabled: Boolean(tenantId && projectId && !existing),
    staleTime: 30 * 1000,
  });

  const receiptQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "goods-receipt", goodsReceiptId),
    queryFn: ({ signal }) => getGoodsReceipt(goodsReceiptId, signal),
    enabled: Boolean(tenantId && goodsReceiptId),
    staleTime: 30 * 1000,
  });
  const receipt = receiptQuery.data;

  const poQuery = useQuery({
    queryKey: tenantQueryKey(tenantId, "purchase-order", receipt?.purchaseOrderId ?? ""),
    queryFn: ({ signal }) => getPurchaseOrder(receipt!.purchaseOrderId, signal),
    enabled: Boolean(tenantId && receipt?.purchaseOrderId),
    staleTime: 30 * 1000,
  });

  const poLines = useMemo(() => {
    const po = poQuery.data?.data;
    const version =
      po?.versions?.find((v) => v.versionNo === po.currentVersionNo) ??
      po?.versions?.[po.versions.length - 1];
    const map = new Map<string, number>();
    for (const line of version?.lines ?? []) {
      map.set(line.id, line.unitPrice);
    }
    return map;
  }, [poQuery.data]);

  const rows = useMemo(() => {
    return (receipt?.lines ?? [])
      .filter((line) => line.acceptedQty > 0)
      .map((line) => ({
        goodsReceiptLineId: line.id,
        lineNo: line.lineNo,
        purchaseOrderLineId: line.purchaseOrderLineId,
        purchaseOrderLineNo: line.purchaseOrderLineNo,
        acceptedQty: line.acceptedQty,
        unitCode: line.unitCode,
        unitPrice: poLines.get(line.purchaseOrderLineId) ?? 0,
      }));
  }, [receipt, poLines]);

  const initialQuantities = useMemo(() => {
    const map: Record<string, number> = {};
    for (const line of existing?.lines ?? []) {
      map[line.goodsReceiptLineId] = line.quantity;
    }
    return map;
  }, [existing]);

  const quantityFor = (goodsReceiptLineId: string) =>
    quantities[goodsReceiptLineId] ?? initialQuantities[goodsReceiptLineId] ?? 0;

  const postedReceipts = (receiptsQuery.data?.items ?? []).filter((r) => r.status === "Posted");

  const selectedLines = rows
    .map((row) => ({ ...row, quantity: quantityFor(row.goodsReceiptLineId) }))
    .filter((row) => row.quantity > 0 && row.quantity <= row.acceptedQty);

  const valid =
    Boolean(projectId) &&
    Boolean(goodsReceiptId) &&
    returnDate !== "" &&
    reason.trim().length > 0 &&
    selectedLines.length > 0;

  const mutation = useMutation({
    mutationFn: () => {
      const lines = selectedLines.map((line) => ({
        goodsReceiptLineId: line.goodsReceiptLineId,
        purchaseOrderLineId: line.purchaseOrderLineId,
        purchaseOrderLineNo: line.purchaseOrderLineNo,
        quantity: line.quantity,
        unitCode: line.unitCode,
        unitPrice: line.unitPrice,
        note: null,
      }));
      if (existing) {
        return updateReturnNote(existing.id, {
          returnDate,
          reason: reason.trim(),
          comment: comment.trim() || null,
          lines,
        });
      }
      return createReturnNote({
        projectId: projectId!,
        goodsReceiptId,
        returnDate,
        reason: reason.trim(),
        comment: comment.trim() || null,
        lines,
      });
    },
    onSuccess: (note) => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "return-notes", projectId) });
      if (note?.id) qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "return-note", note.id) });
      onDone(note);
    },
    onError: (err) => setError(tErrors(resolveErrorKey(err))),
  });

  return (
    <Card className="space-y-4 p-4">
      {error ? <InfoBanner tone="danger">{error}</InfoBanner> : null}
      {existing ? null : (
        <>
          <Field label={t("goodsReceipt")}>
            <Select
              className="h-9 w-full"
              value={goodsReceiptId}
              onChange={(e) => {
                setGoodsReceiptId(e.target.value);
                setQuantities({});
              }}
            >
              <option value="">{t("selectGoodsReceipt")}</option>
              {postedReceipts.map((r) => (
                <option key={r.id} value={r.id}>
                  {r.grnNumber ?? r.id.slice(0, 8)} · {r.receiptDate}
                </option>
              ))}
            </Select>
          </Field>
          {!receiptsQuery.isLoading && postedReceipts.length === 0 ? (
            <p className="text-caption text-muted-foreground">{t("noPostedReceipts")}</p>
          ) : null}
        </>
      )}
      <div className="grid gap-3 sm:grid-cols-3">
        <Field label={t("returnDate")}>
          <Input type="date" value={returnDate} onChange={(e) => setReturnDate(e.target.value)} />
        </Field>
        <Field label={t("returnReason")}>
          <Input value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
        <Field label={t("returnComment")}>
          <Input value={comment} onChange={(e) => setComment(e.target.value)} />
        </Field>
      </div>

      {goodsReceiptId && rows.length === 0 && !receiptQuery.isLoading ? (
        <p className="text-caption text-muted-foreground">{t("noReturnLines")}</p>
      ) : null}

      {rows.length > 0 ? (
        <div className="overflow-x-auto">
          <table className="w-full min-w-[640px] border-collapse text-ui">
            <thead>
              <tr className="border-b border-border text-start text-caption text-muted-foreground">
                <th className="px-2 py-2 text-start font-medium">{t("lines")}</th>
                <th className="px-2 py-2 text-start font-medium">{t("accepted")}</th>
                <th className="px-2 py-2 text-start font-medium">{t("unit")}</th>
                <th className="px-2 py-2 text-start font-medium">{t("unitPrice")}</th>
                <th className="px-2 py-2 text-start font-medium">{t("returnedQty")}</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((row) => {
                const value = quantityFor(row.goodsReceiptLineId);
                return (
                  <tr key={row.goodsReceiptLineId} className="border-b border-border last:border-0">
                    <td className="px-2 py-2">#{row.lineNo}</td>
                    <td className="px-2 py-2"><span className="num">{row.acceptedQty}</span></td>
                    <td className="px-2 py-2">{row.unitCode}</td>
                    <td className="px-2 py-2"><span className="num">{row.unitPrice}</span></td>
                    <td className="px-2 py-2">
                      <Input
                        className="h-8 w-28"
                        type="number"
                        step="any"
                        min="0"
                        max={row.acceptedQty}
                        value={value === 0 ? "" : value}
                        placeholder="0"
                        onChange={(e) => {
                          const next = Number(e.target.value);
                          setQuantities((prev) => ({
                            ...prev,
                            [row.goodsReceiptLineId]: Number.isFinite(next) ? next : 0,
                          }));
                        }}
                      />
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      ) : null}

      <div className="flex gap-2">
        <Button disabled={!valid || mutation.isPending} onClick={() => mutation.mutate()}>
          {existing ? t("updateReturnNote") : t("createReturnNote")}
        </Button>
        <Button variant="outline" onClick={() => onDone()}>
          {tCommon("cancel")}
        </Button>
      </div>
    </Card>
  );
}
