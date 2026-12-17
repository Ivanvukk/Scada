/// <reference types="vite/client" />
import { describe, expect, it } from "vitest";

/** Source of every component file, by path. */
const components = Object.entries(
  import.meta.glob<string>(["./**/*.tsx", "!./**/*.test.tsx", "!./testRender.tsx"], {
    query: "?raw",
    import: "default",
    eager: true,
  }),
);

describe("styles", () => {
  it("FDS-UI-01.5, SDS-UI-92 components take styles only from makeStyles and tokens", () => {
    expect(components.length).toBeGreaterThan(5);
    for (const [path, source] of components) {
      expect(source, path).not.toMatch(/\bstyle=\{/);
      expect(source, path).not.toMatch(/import\s+["'][^"']+\.css["']/);
      expect(source, path).not.toMatch(/#[0-9a-f]{3,8}\b|\brgba?\(|\bhsla?\(/i);
      const pixels = source.match(/\d+px/g) ?? [];
      expect(pixels.filter((size) => size !== "1200px" && size !== "640px"), path).toEqual([]);
    }
  });
});
