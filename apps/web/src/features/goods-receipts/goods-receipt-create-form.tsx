"use client";

import { useState, useEffect, useRef } from "react";
import { useTranslations } from "next-intl";
import { useQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { Card } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
import { Field, Input, Select } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { PERMISSIONS, useCan } from "@/features/authorization";
import { useActiveProject } from "@/features/projects/active-project";
import { tenantQueryKey } from "@/features/tenancy";
import { useAuthStore } from "@/features/auth/store";
import { resolveErrorKey } from "@/lib/api/errors";
import { uploadPlatformFile } from "@/lib/api/files";
import { listPurchaseOrders, getPurchaseOrder } from "@/features/purchase-orders/api";
import { createGoodsReceipt } from "./api";

export function GoodsReceiptCreateForm({ onDone }: { onDone: () => void }) {
  const t = useTranslations("procurementHome");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const userId = useAuthStore((s) => s.user?.id ?? null);
  const { activeProjectId } = useActiveProject();
  const qc = useQueryClient();

  const [poId, setPoId] = useState("");
  const [receiptDate, setReceiptDate] = useState(new Date().toISOString().slice(0, 10));
  const [deliveryNoteNo, setDeliveryNoteNo] = useState("");
  const [vehicleRef, setVehicleRef] = useState("");
  const [comment, setComment] = useState("");
  const [error, setError] = useState<string | null>(null);
  const canUpload = useCan(PERMISSIONS.FILE_UPLOAD);
  const [attachmentKind, setAttachmentKind] = useState("delivery_note");
  const [uploadingFile, setUploadingFile] = useState(false);
  const [attachments, setAttachments] = useState<
    { fileId: string; name: string; kind: string; takenAt: string }[]
  >([]);

  const { data: poList } = useQuery({
    queryKey: tenantQueryKey(tenantId, "purchase-orders", activeProjectId),
    queryFn: ({ signal }) => listPurchaseOrders(activeProjectId!, { pageSize: 100 }, signal),
    enabled: Boolean(tenantId && activeProjectId),
    staleTime: 30 * 1000,
  });

  const { data: poDetail } = useQuery({
    queryKey: tenantQueryKey(tenantId, "purchase-order", poId),
    queryFn: ({ signal }) => getPurchaseOrder(poId, signal),
    enabled: Boolean(poId),
    staleTime: 30 * 1000,
  });

  const issuedPos = (poList?.data?.items ?? []).filter((p) => p.status === "issued" || p.status === "approved" || p.status === "acknowledged" || p.status === "partly_received");

  const currentVersion = poDetail?.data?.versions?.find((v) => v.versionNo === poDetail.data?.currentVersionNo);

  const [lines, setLines] = useState<
    { purchaseOrderLineId: string; purchaseOrderLineNo: number; deliveredQty: number; acceptedQty: number; rejectedQty: number; unitCode: string; condition: string }[]
  >([]);

  const filledForPo = useRef<string | null>(null);
  useEffect(() => {
    if (!currentVersion || !poId) return;
    if (filledForPo.current === poId) return;
    filledForPo.current = poId;
    setLines(
      currentVersion.lines.map((l) => ({
        purchaseOrderLineId: l.id,
        purchaseOrderLineNo: l.lineNo,
        deliveredQty: l.quantity,
        acceptedQty: l.quantity,
        rejectedQty: 0,
        unitCode: l.unitCode,
        condition: "good",
      })),
    );
  }, [currentVersion, poId]);

  const createMutation = useMutation({
    mutationFn: () =>
      createGoodsReceipt({
        projectId: activeProjectId!,
        purchaseOrderId: poId,
        clientRef: crypto.randomUUID(),
        receiptDate,
        receivedBy: userId!,
        deliveryNoteNo: deliveryNoteNo || undefined,
        vehicleRef: vehicleRef || undefined,
        comment: comment || undefined,
        lines,
        attachments:
          attachments.length > 0
            ? attachments.map((a) => ({
                fileId: a.fileId,
                lineNo: null,
                kind: a.kind,
                takenAt: a.takenAt,
              }))
            : undefined,
      }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: tenantQueryKey(tenantId, "goods-receipts", activeProjectId) });
      onDone();
    },
    onError: (err) => setError(tErrors(resolveErrorKey(err))),
  });

  return (
    <div className="space-y-4">
      {error ? <InfoBanner tone="danger">{error}</InfoBanner> : null}
      <Card className="space-y-3 p-4">
        <Field label={t("purchaseOrder")}>
          <select
            className="h-9 w-full rounded-md border border-input bg-background px-3 text-sm"
            value={poId}
            onChange={(e) => {
              setPoId(e.target.value);
              setLines([]);
            }}
          >
            <option value="">—</option>
            {issuedPos.map((p) => (
              <option key={p.id} value={p.id}>
                {p.poNumber}
              </option>
            ))}
          </select>
        </Field>
        <Field label={t("receiptDate")}>
          <Input type="date" value={receiptDate} onChange={(e) => setReceiptDate(e.target.value)} />
        </Field>
        <Field label={t("deliveryNoteNo")}>
          <Input value={deliveryNoteNo} onChange={(e) => setDeliveryNoteNo(e.target.value)} />
        </Field>
        <Field label={t("vehicleRef")}>
          <Input value={vehicleRef} onChange={(e) => setVehicleRef(e.target.value)} />
        </Field>
        <Field label={t("comment")}>
          <Input value={comment} onChange={(e) => setComment(e.target.value)} />
        </Field>
      </Card>

      {lines.length > 0 ? (
        <Card className="space-y-2 p-4">
          <p className="text-ui font-medium">{t("lines")}</p>
          {lines.map((l, idx) => (
            <div key={idx} className="grid grid-cols-5 gap-2">
              <Input
                type="number"
                value={l.deliveredQty}
                onChange={(e) => {
                  const v = Number(e.target.value);
                  setLines((prev) => prev.map((x, i) => (i === idx ? { ...x, deliveredQty: v } : x)));
                }}
                placeholder={t("delivered")}
              />
              <Input
                type="number"
                value={l.acceptedQty}
                onChange={(e) => {
                  const v = Number(e.target.value);
                  setLines((prev) => prev.map((x, i) => (i === idx ? { ...x, acceptedQty: v } : x)));
                }}
                placeholder={t("accepted")}
              />
              <Input
                type="number"
                value={l.rejectedQty}
                onChange={(e) => {
                  const v = Number(e.target.value);
                  setLines((prev) => prev.map((x, i) => (i === idx ? { ...x, rejectedQty: v } : x)));
                }}
                placeholder={t("rejected")}
              />
              <Input
                value={l.unitCode}
                onChange={(e) => {
                  const v = e.target.value;
                  setLines((prev) => prev.map((x, i) => (i === idx ? { ...x, unitCode: v } : x)));
                }}
                placeholder={t("unit")}
              />
              <Input
                value={l.condition}
                onChange={(e) => {
                  const v = e.target.value;
                  setLines((prev) => prev.map((x, i) => (i === idx ? { ...x, condition: v } : x)));
                }}
                placeholder={t("condition")}
              />
            </div>
          ))}
        </Card>
      ) : null}

      {canUpload ? (
        <Card className="space-y-3 p-4">
          <p className="text-ui font-medium">{t("attachments")}</p>
          <div className="flex flex-wrap items-center gap-2">
            <Select
              className="h-9 w-44"
              value={attachmentKind}
              onChange={(e) => setAttachmentKind(e.target.value)}
            >
              <option value="delivery_note">{t("attachmentKindDeliveryNote")}</option>
              <option value="photo">{t("attachmentKindPhoto")}</option>
              <option value="inspection">{t("attachmentKindInspection")}</option>
            </Select>
            <Input
              type="file"
              disabled={uploadingFile}
              onChange={async (e) => {
                const file = e.target.files?.[0];
                e.target.value = "";
                if (!file) return;
                setError(null);
                setUploadingFile(true);
                try {
                  const uploaded = await uploadPlatformFile(file, {
                    projectId: activeProjectId,
                    entityType: "procurement.goods_receipt",
                    category: "evidence",
                  });
                  setAttachments((prev) => [
                    ...prev,
                    {
                      fileId: uploaded.fileId,
                      name: file.name,
                      kind: attachmentKind,
                      takenAt: new Date().toISOString(),
                    },
                  ]);
                } catch (err) {
                  setError(
                    err instanceof Error ? err.message : tErrors(resolveErrorKey(err)),
                  );
                } finally {
                  setUploadingFile(false);
                }
              }}
            />
          </div>
          {uploadingFile ? (
            <p className="text-caption text-muted-foreground">{t("uploadingEvidence")}</p>
          ) : null}
          {attachments.length > 0 ? (
            <ul className="space-y-1 text-caption">
              {attachments.map((att) => (
                <li key={att.fileId} className="flex items-center justify-between gap-2">
                  <span>
                    {att.name} ({att.kind})
                  </span>
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    onClick={() =>
                      setAttachments((prev) => prev.filter((x) => x.fileId !== att.fileId))
                    }
                  >
                    {tCommon("cancel")}
                  </Button>
                </li>
              ))}
            </ul>
          ) : null}
        </Card>
      ) : null}

      <div className="flex gap-2">
        <Button
          disabled={!poId || lines.length === 0 || !userId || uploadingFile || createMutation.isPending}
          onClick={() => createMutation.mutate()}
        >
          {tCommon("save")}
        </Button>
        <Button variant="outline" onClick={onDone}>
          {tCommon("cancel")}
        </Button>
      </div>
    </div>
  );
}
