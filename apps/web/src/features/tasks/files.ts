import type { FileKind } from "./types";

export const kindFrom = (name: string, type: string): FileKind =>
  type.startsWith("image/") ? "image" : /\.(xlsx?|csv)$/i.test(name) ? "sheet" : "file";
