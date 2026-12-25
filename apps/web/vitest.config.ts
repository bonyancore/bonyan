import { defineConfig } from "vitest/config";
import path from "node:path";

export default defineConfig({
  ssr: {
    noExternal: ["next-intl", "next"],
  },
  resolve: {
    alias: {
      "@": path.resolve(__dirname, "src"),
      "@contracts": path.resolve(__dirname, "../../contracts"),
    },
  },
  test: {
    environment: "node",
    include: [
      "src/config/**/*.test.ts",
      "src/lib/**/*.test.ts",
      "src/content/**/*.test.ts",
      "src/components/**/*.test.ts",
      "src/components/**/*.test.tsx",
      "src/features/**/*.test.ts",
      "src/features/**/*.test.tsx",
    ],
  },
});
