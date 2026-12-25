"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Drawer } from "@/components/ui/drawer";
import { Field, Input } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { resolveErrorKey } from "@/lib/api/errors";
import type { Activity, UpdateActivityInput } from "../api";

interface EditActivityDrawerProps {
  activity: Activity | null;
  open: boolean;
  frozen: boolean;
  saving: boolean;
  deleting: boolean;
  onOpenChange: (open: boolean) => void;
  onSave: (activity: Activity, input: UpdateActivityInput) => Promise<void> | void;
  onDelete: (activity: Activity) => Promise<void> | void;
}

function EditActivityForm({
  activity,
  frozen,
  saving,
  deleting,
  onOpenChange,
  onSave,
  onDelete,
}: {
  activity: Activity;
  frozen: boolean;
  saving: boolean;
  deleting: boolean;
  onOpenChange: (open: boolean) => void;
  onSave: (activity: Activity, input: UpdateActivityInput) => Promise<void> | void;
  onDelete: (activity: Activity) => Promise<void> | void;
}) {
  const t = useTranslations("schedule");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");

  const [nameEn, setNameEn] = useState(activity.nameEn ?? "");
  const [nameAr, setNameAr] = useState(activity.nameAr ?? "");
  const [durationDays, setDurationDays] = useState(String(activity.durationDays));
  const [plannedStart, setPlannedStart] = useState(activity.plannedStart?.slice(0, 10) ?? "");
  const [plannedFinish, setPlannedFinish] = useState(activity.plannedFinish?.slice(0, 10) ?? "");
  const [plannedQuantity, setPlannedQuantity] = useState(
    activity.plannedQuantity != null ? String(activity.plannedQuantity) : "",
  );
  const [unitCode, setUnitCode] = useState(activity.unitCode ?? "");
  const [isPinned, setIsPinned] = useState(activity.isPinned);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSave = async () => {
    setError(null);
    const parsedQty = plannedQuantity.trim() === "" ? null : Number(plannedQuantity);
    try {
      await onSave(activity, {
        nameEn: nameEn.trim() || null,
        nameAr: nameAr.trim() || null,
        durationDays: Math.max(0, Number(durationDays) || 0),
        plannedQuantity: parsedQty != null && !Number.isNaN(parsedQty) ? parsedQty : null,
        unitCode: unitCode.trim() || null,
        plannedStart: plannedStart || null,
        plannedFinish: plannedFinish || null,
        isPinned,
        responsibleUserId: activity.responsibleUserId,
      });
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    }
  };

  const handleDelete = async () => {
    setError(null);
    try {
      await onDelete(activity);
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    }
  };

  return (
    <Drawer
      open
      onOpenChange={onOpenChange}
      title={t("editActivityTitle")}
      description={`${activity.wbsCode} · ${activity.activityCode}`}
      closeLabel={tCommon("cancel")}
      size="md"
      footer={
        <div className="flex w-full flex-wrap items-center justify-between gap-2">
          <div>
            {!frozen ? (
              confirmDelete ? (
                <div className="flex items-center gap-2">
                  <Button
                    size="sm"
                    variant="danger"
                    disabled={deleting}
                    onClick={handleDelete}
                  >
                    {t("confirmDeleteActivity")}
                  </Button>
                  <Button
                    size="sm"
                    variant="ghost"
                    disabled={deleting}
                    onClick={() => setConfirmDelete(false)}
                  >
                    {tCommon("cancel")}
                  </Button>
                </div>
              ) : (
                <Button
                  size="sm"
                  variant="ghost"
                  disabled={saving || deleting}
                  onClick={() => setConfirmDelete(true)}
                >
                  <Trash2 className="h-4 w-4" aria-hidden />
                  {t("deleteActivity")}
                </Button>
              )
            ) : null}
          </div>
          <div className="flex items-center gap-2">
            <Button size="sm" variant="outline" onClick={() => onOpenChange(false)}>
              {tCommon("cancel")}
            </Button>
            {!frozen ? (
              <Button size="sm" disabled={saving || deleting} onClick={handleSave}>
                {tCommon("save")}
              </Button>
            ) : null}
          </div>
        </div>
      }
    >
      <div className="space-y-4">
        {frozen ? <InfoBanner tone="warn">{t("frozenNotice")}</InfoBanner> : null}
        {error ? <InfoBanner tone="danger">{error}</InfoBanner> : null}

        <Field id="edit-act-name-en" label={t("nameEn")}>
          <Input
            id="edit-act-name-en"
            value={nameEn}
            disabled={frozen}
            onChange={(e) => setNameEn(e.target.value)}
          />
        </Field>
        <Field id="edit-act-name-ar" label={t("nameAr")}>
          <Input
            id="edit-act-name-ar"
            value={nameAr}
            disabled={frozen}
            onChange={(e) => setNameAr(e.target.value)}
          />
        </Field>
        <div className="grid gap-3 sm:grid-cols-2">
          <Field id="edit-act-duration" label={t("durationDays")}>
            <Input
              id="edit-act-duration"
              type="number"
              min="0"
              value={durationDays}
              disabled={frozen}
              onChange={(e) => setDurationDays(e.target.value)}
            />
          </Field>
          <Field id="edit-act-unit" label={t("unitCode")}>
            <Input
              id="edit-act-unit"
              value={unitCode}
              disabled={frozen}
              onChange={(e) => setUnitCode(e.target.value)}
            />
          </Field>
        </div>
        <Field id="edit-act-qty" label={t("plannedQuantity")}>
          <Input
            id="edit-act-qty"
            type="number"
            min="0"
            step="any"
            value={plannedQuantity}
            disabled={frozen}
            onChange={(e) => setPlannedQuantity(e.target.value)}
          />
        </Field>
        <div className="grid gap-3 sm:grid-cols-2">
          <Field id="edit-act-start" label={t("plannedStart")}>
            <Input
              id="edit-act-start"
              type="date"
              value={plannedStart}
              disabled={frozen}
              onChange={(e) => setPlannedStart(e.target.value)}
            />
          </Field>
          <Field id="edit-act-finish" label={t("plannedFinish")}>
            <Input
              id="edit-act-finish"
              type="date"
              value={plannedFinish}
              disabled={frozen}
              onChange={(e) => setPlannedFinish(e.target.value)}
            />
          </Field>
        </div>
        <label className="flex items-center gap-2 text-ui text-foreground">
          <input
            type="checkbox"
            className="h-4 w-4 rounded border-border accent-primary"
            checked={isPinned}
            disabled={frozen}
            onChange={(e) => setIsPinned(e.target.checked)}
          />
          <span>{t("pinnedActivity")}</span>
        </label>
      </div>
    </Drawer>
  );
}

export function EditActivityDrawer({
  activity,
  open,
  frozen,
  saving,
  deleting,
  onOpenChange,
  onSave,
  onDelete,
}: EditActivityDrawerProps) {
  if (!open || !activity) {
    return null;
  }

  return (
    <EditActivityForm
      key={`${activity.id}-${activity.rowVersion}`}
      activity={activity}
      frozen={frozen}
      saving={saving}
      deleting={deleting}
      onOpenChange={onOpenChange}
      onSave={onSave}
      onDelete={onDelete}
    />
  );
}
