"use client";

import { useState, type FormEvent } from "react";
import { useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { resolveErrorKey } from "@/lib/api/errors";
import { canEditComment } from "./model";
import type { Comment } from "./types";

export type MentionMember = { id: string; name: string };

type CommentsSectionProps = {
  items: Comment[];
  loading?: boolean;
  onAdd: (text: string, mentionedUserIds?: string[]) => void | Promise<void>;
  onEdit?: (commentId: string, text: string) => void | Promise<void>;
  onDelete?: (commentId: string) => void | Promise<void>;
  members?: MentionMember[];
  currentUserId?: string | null;
  canModerate?: boolean;
};

const avatar =
  "inline-flex size-8 shrink-0 items-center justify-center rounded-md bg-accent text-xs font-bold text-accent-foreground";

export function CommentsSection({
  items,
  loading,
  onAdd,
  onEdit,
  onDelete,
  members = [],
  currentUserId,
  canModerate = false,
}: CommentsSectionProps) {
  const t = useTranslations("tasks.drawer");
  const tErrors = useTranslations("errors");
  const [text, setText] = useState("");
  const [mentionedIds, setMentionedIds] = useState<string[]>([]);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [editText, setEditText] = useState("");
  const [now] = useState(() => Date.now());
  const empty = text.trim() === "";

  const mentionedNames = mentionedIds
    .map((id) => members.find((member) => member.id === id)?.name)
    .filter((name): name is string => Boolean(name));

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (empty || pending) return;
    setPending(true);
    setError(null);
    try {
      await onAdd(text.trim(), mentionedIds.length > 0 ? mentionedIds : undefined);
      setText("");
      setMentionedIds([]);
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    } finally {
      setPending(false);
    }
  };

  const saveEdit = async (commentId: string) => {
    if (!onEdit || editText.trim() === "" || pending) return;
    setPending(true);
    setError(null);
    try {
      await onEdit(commentId, editText.trim());
      setEditingId(null);
      setEditText("");
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    } finally {
      setPending(false);
    }
  };

  const remove = async (commentId: string) => {
    if (!onDelete || pending) return;
    setPending(true);
    setError(null);
    try {
      await onDelete(commentId);
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    } finally {
      setPending(false);
    }
  };

  return (
    <section className="flex flex-col gap-4">
      <h3 className="text-overline font-medium text-ink-600">
        {t("comments")} <span className="num">{items.length}</span>
      </h3>
      {error && <p role="alert" className="text-caption text-danger">{error}</p>}
      {loading ? (
        <p className="rounded-md bg-muted px-4 py-3 text-caption text-ink-600">{t("loading")}</p>
      ) : items.length === 0 ? (
        <p className="rounded-md bg-muted px-4 py-3 text-caption text-ink-600">{t("commentsEmpty")}</p>
      ) : (
        <ul className="flex flex-col gap-4">
          {items.map((comment) => {
            const isAuthor = Boolean(currentUserId && comment.authorId === currentUserId);
            const editable =
              Boolean(onEdit) &&
              canEditComment(comment.createdAt, now, isAuthor, canModerate);
            const deletable = Boolean(onDelete) && (isAuthor || canModerate);
            return (
              <li key={comment.id} className="flex gap-3">
                <span className={avatar}>{comment.author.split(" ").at(-1)?.charAt(0)}</span>
                <div className="flex min-w-0 flex-1 flex-col gap-1">
                  <div className="flex items-baseline gap-2">
                    <span className="text-ui font-semibold">{comment.author}</span>
                    <span className="text-caption text-ink-600">{comment.when}</span>
                    {comment.edited && (
                      <span className="text-caption text-ink-600">({t("edited")})</span>
                    )}
                    {(editable || deletable) && editingId !== comment.id && (
                      <span className="ms-auto flex gap-2">
                        {editable && (
                          <button
                            type="button"
                            className="text-caption font-semibold text-primary"
                            onClick={() => {
                              setEditingId(comment.id);
                              setEditText(comment.text);
                            }}
                          >
                            {t("edit")}
                          </button>
                        )}
                        {deletable && (
                          <button
                            type="button"
                            className="text-caption font-semibold text-danger"
                            disabled={pending}
                            onClick={() => void remove(comment.id)}
                          >
                            {t("delete")}
                          </button>
                        )}
                      </span>
                    )}
                  </div>
                  {editingId === comment.id ? (
                    <div className="flex flex-col gap-2">
                      <textarea
                        rows={3}
                        value={editText}
                        onChange={(event) => setEditText(event.target.value)}
                        aria-label={t("edit")}
                        className="resize-none rounded-md bg-muted p-3 text-ui outline-offset-2"
                      />
                      <div className="flex justify-end gap-2">
                        <Button
                          variant="ghost"
                          size="sm"
                          onClick={() => {
                            setEditingId(null);
                            setEditText("");
                          }}
                        >
                          {t("cancel")}
                        </Button>
                        <Button
                          size="sm"
                          disabled={editText.trim() === "" || pending}
                          onClick={() => void saveEdit(comment.id)}
                        >
                          {t("save")}
                        </Button>
                      </div>
                    </div>
                  ) : (
                    <p className="text-ui whitespace-pre-wrap text-ink-900">{comment.text}</p>
                  )}
                </div>
              </li>
            );
          })}
        </ul>
      )}
      <form onSubmit={submit} className="flex flex-col gap-2">
        {members.length > 0 && (
          <label className="flex items-center gap-2 text-caption text-ink-600">
            <span>{t("mention")}</span>
            <select
              value=""
              aria-label={t("mention")}
              onChange={(event) => {
                const id = event.target.value;
                if (!id) return;
                const member = members.find((entry) => entry.id === id);
                if (!member) return;
                setText((current) =>
                  current.trim() === "" ? `@${member.name} ` : `${current} @${member.name} `,
                );
                setMentionedIds((current) =>
                  current.includes(id) ? current : [...current, id],
                );
              }}
              className="h-8 rounded-md bg-muted px-2 text-ui"
            >
              <option value="">{t("mentionPlaceholder")}</option>
              {members.map((member) => (
                <option key={member.id} value={member.id}>
                  {member.name}
                </option>
              ))}
            </select>
            {mentionedNames.length > 0 && (
              <span className="truncate">{t("mentioned", { names: mentionedNames.join(", ") })}</span>
            )}
          </label>
        )}
        <textarea
          value={text}
          onChange={(event) => setText(event.target.value)}
          onKeyDown={(event) => {
            if (event.key === "Enter" && (event.metaKey || event.ctrlKey)) void submit(event);
          }}
          rows={3}
          aria-label={t("comments")}
          placeholder={t("commentPlaceholder")}
          className="resize-none rounded-md bg-muted p-3 text-ui outline-offset-2 placeholder:text-ink-600"
        />
        <Button type="submit" size="sm" disabled={empty || pending} className="self-end">
          {pending ? t("sending") : t("send")}
        </Button>
      </form>
    </section>
  );
}
