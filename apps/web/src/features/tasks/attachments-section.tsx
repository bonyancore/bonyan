"use client";

import { useRef, useState } from "react";
import { Download, FileSpreadsheet, FileText, ImageIcon, Paperclip } from "lucide-react";
import { useFormatter, useTranslations } from "next-intl";
import { Button } from "@/components/ui/button";
import { resolveErrorKey } from "@/lib/api/errors";
import { getFileDownloadUrl } from "@/lib/api/files";
import type { Attachment, FileKind } from "./types";

const icons = { file: FileText, image: ImageIcon, sheet: FileSpreadsheet } satisfies Record<FileKind, unknown>;

type AttachmentsSectionProps = {
  items: Attachment[];
  loading?: boolean;
  onAdd: (files: File[]) => void | Promise<void>;
};

export function AttachmentsSection({ items, loading, onAdd }: AttachmentsSectionProps) {
  const t = useTranslations("tasks.drawer");
  const tErrors = useTranslations("errors");
  const format = useFormatter();
  const input = useRef<HTMLInputElement>(null);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const download = async (id: string) => {
    setError(null);
    try {
      const response = await getFileDownloadUrl(id);
      window.open(response.url, "_blank", "noopener,noreferrer");
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    }
  };

  const upload = async (files: File[]) => {
    if (files.length === 0 || pending) return;
    setPending(true);
    setError(null);
    try {
      await onAdd(files);
    } catch (err) {
      setError(tErrors(resolveErrorKey(err)));
    } finally {
      setPending(false);
    }
  };

  return (
    <section className="flex flex-col gap-3">
      <div className="flex items-center gap-2">
        <h3 className="text-overline font-medium text-ink-600">
          {t("attachments")} <span className="num">{items.length}</span>
        </h3>
        <Button
          variant="ghost"
          size="sm"
          className="ms-auto"
          disabled={pending}
          onClick={() => input.current?.click()}
        >
          <Paperclip aria-hidden className="size-4" />
          {pending ? t("uploading") : t("attach")}
        </Button>
        <input
          ref={input}
          type="file"
          multiple
          hidden
          onChange={(event) => {
            void upload(Array.from(event.target.files ?? []));
            event.target.value = "";
          }}
        />
      </div>
      {error && <p role="alert" className="text-caption text-danger">{error}</p>}
      {loading ? (
        <p className="rounded-md bg-muted px-4 py-3 text-caption text-ink-600">{t("loading")}</p>
      ) : items.length === 0 ? (
        <p className="rounded-md bg-muted px-4 py-3 text-caption text-ink-600">{t("attachmentsEmpty")}</p>
      ) : (
        <ul className="grid gap-2 sm:grid-cols-2">
          {items.map(({ id, name, sizeKb, kind }) => {
            const Icon = icons[kind];
            return (
              <li key={id} className="flex items-center gap-3 rounded-md bg-muted px-3 py-2.5">
                <span className="inline-flex size-8 shrink-0 items-center justify-center rounded-md bg-card text-primary">
                  <Icon aria-hidden className="size-4" />
                </span>
                <span className="min-w-0 flex-1">
                  <span className="num block truncate text-ui font-semibold">{name}</span>
                  <span className="block text-caption text-ink-600">
                    {t("kb", { value: format.number(sizeKb, "integer") })}
                  </span>
                </span>
                <Button
                  variant="ghost"
                  size="icon"
                  aria-label={t("download")}
                  onClick={() => void download(id)}
                >
                  <Download aria-hidden className="size-4" />
                </Button>
              </li>
            );
          })}
        </ul>
      )}
    </section>
  );
}
