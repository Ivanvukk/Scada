import { act, renderHook } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { useApiLoad } from "./useApiLoad";

/** A promise that the test resolves by hand. */
function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((done) => {
    resolve = done;
  });
  return { promise, resolve };
}

describe("useApiLoad", () => {
  it("SDS-UI-127 ignores a response that arrives after a newer request started", async () => {
    const answers = { a: deferred<string>(), b: deferred<string>() };
    const { result, rerender } = renderHook(
      ({ key }: { key: "a" | "b" }) => useApiLoad(() => answers[key].promise, [key]),
      { initialProps: { key: "a" as "a" | "b" } },
    );

    rerender({ key: "b" });
    await act(async () => answers.b.resolve("answer b"));
    expect(result.current.result).toBe("answer b");

    await act(async () => answers.a.resolve("answer a"));
    expect(result.current.result).toBe("answer b");
  });

  it("SDS-UI-127 ignores a response that arrives after unmount", async () => {
    const answer = deferred<string>();
    let applied = false;
    const { unmount } = renderHook(() => {
      const load = useApiLoad(() => answer.promise, []);
      applied ||= load.result !== undefined;
      return load;
    });

    unmount();
    await act(async () => answer.resolve("late"));

    expect(applied).toBe(false);
  });
});
