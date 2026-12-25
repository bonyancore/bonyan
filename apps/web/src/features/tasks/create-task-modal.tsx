"use client";

import * as React from "react";
import { useTranslations } from "next-intl";
import { ConfirmDialog } from "@/components/ui/confirm-dialog";
import { Field, Input, Textarea } from "@/components/ui/field";
import { InfoBanner } from "@/components/ui/info-banner";
import { resolveErrorKey } from "@/lib/api/errors";
import { useCreateTask } from "./mutations";

type CreateTaskModalProps = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  projectId: string | null;
  members: readonly { id: string; name: string }[];
};

const KINDS = ["action", "review", "snag", "follow_up", "manual"] as const;
const PRIORITIES = ["low", "normal", "high", "urgent"] as const;

export function CreateTaskModal({
  open,
  onOpenChange,
  projectId,
  members,
}: CreateTaskModalProps) {
  const t = useTranslations("tasks");
  const tCommon = useTranslations("common");
  const tErrors = useTranslations("errors");
  const createMutation = useCreateTask();

  const [title, setTitle] = React.useState("");
  const [description, setDescription] = React.useState("");
  const [kind, setKind] = React.useState<string>("manual");
  const [priority, setPriority] = React.useState<string>("normal");
  const [dueDate, setDueDate] = React.useState("");
  const [assigneeId, setAssigneeId] = React.useState("");
  const [errorMsg, setErrorMsg] = React.useState<string | null>(null);

  const handleConfirm = async () => {
    setErrorMsg(null);
    try {
      await createMutation.mutateAsync({
        title: title.trim(),
        description: description.trim() || null,
        kind,
        priority,
        dueDate: dueDate.trim() || null,
        assigneeId: assigneeId || null,
        projectId: projectId ?? null,
        entityType: null,
        entityId: null,
        link: null,
      });
      setTitle("");
      setDescription("");
      setKind("manual");
      setPriority("normal");
      setDueDate("");
      setAssigneeId("");
      onOpenChange(false);
    } catch (err) {
      setErrorMsg(tErrors(resolveErrorKey(err)));
    }
  };

  return (
    <ConfirmDialog
      open={open}
      onOpenChange={onOpenChange}
      title={t("create.title")}
      confirmLabel={t("create.submit")}
      cancelLabel={tCommon("cancel")}
      loading={createMutation.isPending}
      disabled={!title.trim()}
      onConfirm={() => void handleConfirm()}
    >
      <div className="space-y-3">
        {errorMsg ? <InfoBanner tone="danger">{errorMsg}</InfoBanner> : null}
        <Field id="task-create-title" label={t("create.taskTitle")} required>
          <Input
            id="task-create-title"
            value={title}
            onChange={(e) => setTitle(e.target.value)}
          />
        </Field>
        <Field id="task-create-desc" label={t("create.description")}>
          <Textarea
            id="task-create-desc"
            value={description}
            onChange={(e) => setDescription(e.target.value)}
          />
        </Field>
        <div className="grid gap-3 sm:grid-cols-2">
          <Field id="task-create-kind" label={t("table.kind")}>
            <select
              id="task-create-kind"
              value={kind}
              onChange={(e) => setKind(e.target.value)}
              className="h-10 w-full rounded-md border border-input bg-card px-3 text-ui"
            >
              {KINDS.map((k) => (
                <option key={k} value={k}>
                  {t(`kinds.${k}`)}
                </option>
              ))}
            </select>
          </Field>
          <Field id="task-create-priority" label={t("create.priority")}>
            <select
              id="task-create-priority"
              value={priority}
              onChange={(e) => setPriority(e.target.value)}
              className="h-10 w-full rounded-md border border-input bg-card px-3 text-ui"
            >
              {PRIORITIES.map((p) => (
                <option key={p} value={p}>
                  {p}
                </option>
              ))}
            </select>
          </Field>
        </div>
        <div className="grid gap-3 sm:grid-cols-2">
          <Field id="task-create-due" label={t("table.due")}>
            <Input
              id="task-create-due"
              type="date"
              value={dueDate}
              onChange={(e) => setDueDate(e.target.value)}
            />
          </Field>
          <Field id="task-create-assignee" label={t("table.assignee")}>
            <select
              id="task-create-assignee"
              value={assigneeId}
              onChange={(e) => setAssigneeId(e.target.value)}
              className="h-10 w-full rounded-md border border-input bg-card px-3 text-ui"
            >
              <option value="">{t("unassigned")}</option>
              {members.map((m) => (
                <option key={m.id} value={m.id}>
                  {m.name}
                </option>
              ))}
            </select>
          </Field>
        </div>
      </div>
    </ConfirmDialog>
  );
}
