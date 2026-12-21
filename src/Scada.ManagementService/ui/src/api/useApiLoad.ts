import { useCallback, useEffect, useState, type DependencyList } from "react";

/** Latest load result of a screen, and a function to load again. */
export interface ApiLoad<T> {
  /** Result of the latest request, undefined before the first one answers. */
  result: T | undefined;
  /** Runs the fetcher again with the current deps. */
  reload: () => void;
}

/** Runs the fetcher when deps change. A fetcher that returns undefined sends no request. */
// SDS-UI-127 — Load on deps change, ignore stale and unmounted answers
export function useApiLoad<T>(fetcher: () => Promise<T> | undefined, deps: DependencyList): ApiLoad<T> {
  const [result, setResult] = useState<T | undefined>(undefined);
  const [reloads, setReloads] = useState(0);

  useEffect(() => {
    let current = true;
    void fetcher()?.then((value) => {
      // SDS-UI-127 — Drop an answer after a newer request or unmount
      if (current) {
        setResult(value);
      }
    });
    return () => {
      current = false;
    };
    // The fetcher is read from the render that changed deps, so it is not a dependency itself.
  }, [...deps, reloads]);

  const reload = useCallback(() => setReloads((count) => count + 1), []);
  return { result, reload };
}
