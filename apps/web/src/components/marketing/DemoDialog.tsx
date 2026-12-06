"use client";

import { useEffect, useRef, useState, type FormEvent } from "react";
import type { MarketingContent } from "@/content/marketing/types";
import { useMarketing } from "./scene/MarketingContext";

export function DemoDialog({ content }: { content: MarketingContent }) {
  const { dialogOpen, dialogKind, closeDialog } = useMarketing();
  const dialogRef = useRef<HTMLDialogElement | null>(null);
  const previousFocusRef = useRef<HTMLElement | null>(null);

  const [name, setName] = useState("");
  const [company, setCompany] = useState("");
  const [role, setRole] = useState(content.roles.items[0]?.name ?? "");
  const [output, setOutput] = useState("");

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) return;

    if (dialogOpen && !dialog.open) {
      previousFocusRef.current = document.activeElement as HTMLElement | null;
      setOutput("");
      dialog.showModal();
    } else if (!dialogOpen && dialog.open) {
      dialog.close();
      previousFocusRef.current?.focus();
    }
  }, [dialogOpen]);

  const title = dialogKind === "talk" ? content.dialog.talkTitle : content.dialog.demoTitle;

  const handleSubmit = (e: FormEvent) => {
    e.preventDefault();
    const text = `${title}\n${name}, ${role}\n${company}`;
    if (navigator.clipboard?.writeText) {
      navigator.clipboard.writeText(text).then(
        () => setOutput(content.dialog.copiedMessage),
        () => setOutput(text),
      );
    } else {
      setOutput(text);
    }
  };

  return (
    <dialog
      ref={dialogRef}
      aria-labelledby="mk-dialog-title"
      onClose={() => closeDialog()}
    >
      <form method="dialog" className="dialog-close">
        <button type="submit" className="link">
          {content.dialog.close}
        </button>
      </form>
      <h3 id="mk-dialog-title">{title}</h3>
      <p>{content.dialog.note}</p>
      <form data-request onSubmit={handleSubmit}>
        <label htmlFor="f-name">{content.dialog.nameLabel}</label>
        <input
          id="f-name"
          required
          autoComplete="name"
          value={name}
          onChange={(e) => setName(e.target.value)}
        />
        <label htmlFor="f-co">{content.dialog.companyLabel}</label>
        <input
          id="f-co"
          required
          autoComplete="organization"
          value={company}
          onChange={(e) => setCompany(e.target.value)}
        />
        <label htmlFor="f-role">{content.dialog.roleLabel}</label>
        <select id="f-role" value={role} onChange={(e) => setRole(e.target.value)}>
          {content.roles.items.map((r) => (
            <option key={r.id} value={r.name}>
              {r.name}
            </option>
          ))}
        </select>
        <button type="submit" className="btn btn-primary">
          {content.dialog.copyButton}
        </button>
        <output aria-live="polite">{output}</output>
      </form>
    </dialog>
  );
}
