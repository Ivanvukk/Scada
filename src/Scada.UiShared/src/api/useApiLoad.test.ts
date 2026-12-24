import { act, renderHook } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { useApiLoad } from "./useApiLoad";

/** Every value passed to a state setter of the hook, so a late answer is seen even after unmount. */
const setterCalls = vi.hoisted(() => [] as unknown[]);

vi.mock("react", async (importOriginal) => {
  const react = await importOriginal<typeof import("react")>();
  const useState = ((initial: unknown) => {
    const [value, set] = react.useState(initial);
    const recorded = react.useCallback((next: unknown) => {
      setterCalls.push(next);
      set(next);
    }, []);
    return [value, recorded];
  }) as typeof react.useState;
  return { ...react, useState };
});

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
    const { unmount } = renderHook(() => useApiLoad(() => answer.promise, []));
    setterCalls.length = 0;

    unmount();
    await act(async () => answer.resolve("late"));

    expect(setterCalls).not.toContain("late");
  });

  it("SDS-UI-127 sends no request and has no result while the fetcher returns undefined", async () => {
    const fetcher = vi.fn((): Promise<string> | undefined => undefined);
    const { result } = renderHook(() => useApiLoad(fetcher, []));

    await act(async () => {});

    expect(fetcher).toHaveBeenCalledTimes(1);
    expect(result.current.result).toBeUndefined();
  });

  it("SDS-UI-127 reload runs the fetcher again and shows its new result", async () => {
    let requests = 0;
    const fetcher = vi.fn(() => Promise.resolve(`answer ${++requests}`));
    const { result } = renderHook(() => useApiLoad(fetcher, []));
    await act(async () => {});
    expect(result.current.result).toBe("answer 1");

    await act(async () => result.current.reload());

    expect(fetcher).toHaveBeenCalledTimes(2);
    expect(result.current.result).toBe("answer 2");
  });
});
