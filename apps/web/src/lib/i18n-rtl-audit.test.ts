import fs from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";
import arMessages from "../../messages/ar.json";
import enMessages from "../../messages/en.json";

function flattenKeys(obj: Record<string, unknown>, prefix = ""): Record<string, string> {
  const result: Record<string, string> = {};
  for (const [key, val] of Object.entries(obj)) {
    const fullKey = prefix ? `${prefix}.${key}` : key;
    if (typeof val === "string") {
      result[fullKey] = val;
    } else if (val && typeof val === "object" && !Array.isArray(val)) {
      Object.assign(result, flattenKeys(val as Record<string, unknown>, fullKey));
    }
  }
  return result;
}

function collectFiles(dir: string, acc: string[] = []): string[] {
  if (!fs.existsSync(dir)) return acc;
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      collectFiles(full, acc);
    } else if (
      (entry.name.endsWith(".ts") || entry.name.endsWith(".tsx")) &&
      !entry.name.endsWith(".test.ts") &&
      !entry.name.endsWith(".test.tsx")
    ) {
      acc.push(full);
    }
  }
  return acc;
}

describe("i18n and RTL audit", () => {
  it("has identical non-empty keys in ar.json and en.json", () => {
    const arFlat = flattenKeys(arMessages as unknown as Record<string, unknown>);
    const enFlat = flattenKeys(enMessages as unknown as Record<string, unknown>);

    for (const [k, v] of Object.entries(enFlat)) {
      expect(arFlat[k], `Missing ar translation for ${k}`).toBeTruthy();
      expect(v.trim().length, `Empty en translation for ${k}`).toBeGreaterThan(0);
    }
    for (const [k, v] of Object.entries(arFlat)) {
      expect(enFlat[k], `Missing en translation for ${k}`).toBeTruthy();
      expect(v.trim().length, `Empty ar translation for ${k}`).toBeGreaterThan(0);
    }
  });

  it("uses logical CSS properties only across platform/operator UI files", () => {
    const srcRoot = path.resolve(__dirname, "..");
    const targetDirs = [
      path.join(srcRoot, "components/ui"),
      path.join(srcRoot, "components/shell"),
      path.join(srcRoot, "features/approvals"),
      path.join(srcRoot, "features/audit"),
      path.join(srcRoot, "features/auth"),
      path.join(srcRoot, "features/authorization"),
      path.join(srcRoot, "features/entitlements"),
      path.join(srcRoot, "features/notifications"),
      path.join(srcRoot, "features/operator"),
      path.join(srcRoot, "features/roles"),
      path.join(srcRoot, "app/[locale]/operator"),
    ];

    const physicalClassPattern =
      /(?:^|[\s"'`])(?:ml-|mr-|pl-|pr-|left-|right-|text-left|text-right|border-l-|border-r-)/;

    for (const dir of targetDirs) {
      for (const file of collectFiles(dir)) {
        const content = fs.readFileSync(file, "utf8");
        expect(
          physicalClassPattern.test(content),
          `Physical LTR/RTL class found in ${path.relative(srcRoot, file)}`,
        ).toBe(false);
      }
    }
  });
});
