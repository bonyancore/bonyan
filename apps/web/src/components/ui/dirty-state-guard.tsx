"use client";

import { useEffect } from "react";

/**
 * Warns the user before leaving the page when a form is dirty.
 * Uses the browser beforeunload event. Route-change guarding is left to
 * the caller (Next.js app router) when needed.
 */
export function DirtyStateGuard({ dirty, message }: { dirty: boolean; message?: string }) {
  useEffect(() => {
    if (!dirty) return;
    const handler = (event: BeforeUnloadEvent) => {
      event.preventDefault();
      event.returnValue = message ?? "";
      return message ?? "";
    };
    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, [dirty, message]);
  return null;
}

export default DirtyStateGuard;
