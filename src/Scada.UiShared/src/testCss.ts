/** Text of every CSS rule that applies a class of the element, as Griffel inserted it. */
// SDS-PUI-17 — Shared CSS rule reader for tests
export function cssOf(element: Element): string {
  const classes = Array.from(element.classList, (name) => `.${name}`);
  return Array.from(document.styleSheets)
    .flatMap((sheet) => Array.from(sheet.cssRules))
    .filter((rule) => rule instanceof CSSStyleRule && classes.some((name) => rule.selectorText.split(/[\s,:>[]/).includes(name)))
    .map((rule) => rule.cssText)
    .join("\n");
}
