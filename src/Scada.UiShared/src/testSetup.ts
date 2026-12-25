// jsdom has no ResizeObserver, which the Fluent MessageBar uses for its layout.
class NoResizeObserver {
  observe(): void {}
  unobserve(): void {}
  disconnect(): void {}
}

// SDS-PUI-17 — Shared test setup for jsdom
globalThis.ResizeObserver ??= NoResizeObserver as unknown as typeof ResizeObserver;
